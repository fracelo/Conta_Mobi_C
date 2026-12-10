using ContaMobi.Data;
using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace ContaMobi.Services
{
    public class ResultadoImportacaoShopee
    {
        public int TotalLinhasPlanilha { get; set; }
        public int Importados { get; set; }
        public int IgnoradosJaExistentes { get; set; }
        public int IgnoradosJaNoCaixa { get; set; }
        public int IgnoradosPorStatus { get; set; }
        public int IgnoradosDuplicadosPlanilha { get; set; }
        public int IgnoradosSemDataEnvio { get; set; }
        public decimal TotalValorLiquidoImportado { get; set; }
    }

    public static class ImportacaoShopeeService
    {
        private static readonly CultureInfo _culturaPtBr = new("pt-BR");

        private const string NomeContaShopee = "Shopee Interno";
        private const string NomeCategoriaShopee = "Vendas Shopee";
        private const string NomeEntidadeShopee = "Shopee";
        private const int IntervaloDiasPadrao = 20;

        public static ResultadoImportacaoShopee ImportarPlanilhaXlsx(string caminhoArquivo)
        {
            if (string.IsNullOrWhiteSpace(caminhoArquivo) || !File.Exists(caminhoArquivo))
                throw new FileNotFoundException("Arquivo XLSX não encontrado.", caminhoArquivo);

            ContasPRBaixaService.GarantirColunasBaixa();

            var linhas = LerLinhasXlsx(caminhoArquivo);
            if (linhas.Count < 2)
                throw new InvalidOperationException("A planilha não possui dados suficientes para importação.");

            // Mapeia os índices das colunas pelo cabeçalho (linha 0)
            var cabecalho = linhas[0];
            int idxIdPedido = LocalizarColuna(cabecalho, "ID do pedido", "ID do Pedido");
            int idxStatus = LocalizarColuna(cabecalho, "Status do pedido", "Status");
            int idxDataEnvio = LocalizarColuna(cabecalho, "Data prevista de envio", "Data Prevista de Envio");
            int idxValorTotal = LocalizarColuna(cabecalho, "Valor Total");
            int idxTcm = LocalizarColuna(cabecalho, "Taxa de comissão líquida", "Taxa Comissao Liquida");
            int idxTsl = LocalizarColuna(cabecalho, "Taxa de serviço líquida", "Taxa de Servico Liquida");

            if (idxIdPedido < 0 || idxStatus < 0 || idxDataEnvio < 0 || idxValorTotal < 0 || idxTcm < 0 || idxTsl < 0)
            {
                throw new InvalidOperationException(
                    "Colunas obrigatórias não encontradas na planilha.\n" +
                    "Verifique se o arquivo é o relatório de pedidos da Shopee (.xlsx).");
            }

            using var db = new AppDbContext();

            // 1. Localiza os cadastros fixos já existentes no SQLite
            var contaShopee = db.ContasCorrentes
                .AsNoTracking()
                .ToList()
                .FirstOrDefault(c => TextoIgual(c.Descricao, NomeContaShopee));

            if (contaShopee == null)
                throw new InvalidOperationException($"Conta Corrente '{NomeContaShopee}' não encontrada no banco.");

            var categoriaShopee = db.Categorias
                .AsNoTracking()
                .ToList()
                .FirstOrDefault(c => TextoIgual(c.Descricao, NomeCategoriaShopee));

            if (categoriaShopee == null)
                throw new InvalidOperationException($"Categoria '{NomeCategoriaShopee}' não encontrada no banco.");

            var entidadeShopee = db.Entidades
                .AsNoTracking()
                .ToList()
                .FirstOrDefault(e => TextoIgual(e.NomeRazao, NomeEntidadeShopee));

            if (entidadeShopee == null)
                throw new InvalidOperationException($"Cliente Pagador (Entidade) '{NomeEntidadeShopee}' não encontrado no banco.");

            string usuarioUuid = ObterUsuarioUuidLocal(db);

            // 2. Carrega números de documento já lançados em Contas a Receber
            var docsExistentes = new HashSet<string>(
                db.Set<ContaPR>()
                    .AsNoTracking()
                    .Where(c => c.Tipo == "R" && c.NumeroDocumento != null && c.NumeroDocumento != "")
                    .Select(c => c.NumeroDocumento!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            // 3. Carrega números de documento já existentes no Lançamento de Contas (Caixa)
            var docsExistentesNoCaixa = new HashSet<string>(
                db.Set<LancamentoConta>()
                    .AsNoTracking()
                    .Where(l => l.NumeroDocumento != null && l.NumeroDocumento != "")
                    .Select(l => l.NumeroDocumento!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            // Controle de duplicidade dentro da própria planilha (mesmo ID + mesmo Valor Total)
            var vistosNaPlanilha = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool possuiTabelaParcelas = db.Model.FindEntityType(typeof(ContaPRParcela)) != null;

            var resultado = new ResultadoImportacaoShopee
            {
                TotalLinhasPlanilha = linhas.Count - 1
            };

            using var trans = db.Database.BeginTransaction();
            try
            {
                for (int i = 1; i < linhas.Count; i++)
                {
                    var row = linhas[i];

                    string idPedido = ObterCelula(row, idxIdPedido).Trim();
                    if (string.IsNullOrWhiteSpace(idPedido))
                        continue;

                    string status = ObterCelula(row, idxStatus).Trim();
                    string statusNorm = Normalizar(status);

                    // Desconsidera Cancelado e Não pago
                    if (statusNorm.Contains("cancelado") || statusNorm.Contains("nao pago"))
                    {
                        resultado.IgnoradosPorStatus++;
                        continue;
                    }

                    decimal valorTotal = ParseDecimal(ObterCelula(row, idxValorTotal));
                    decimal tcm = ParseDecimal(ObterCelula(row, idxTcm));
                    decimal tsl = ParseDecimal(ObterCelula(row, idxTsl));

                    // Se houver 2+ linhas do mesmo pedido com o mesmo Valor Total, considera apenas 1
                    string chaveDedup = $"{idPedido}|{valorTotal.ToString("F2", CultureInfo.InvariantCulture)}";
                    if (!vistosNaPlanilha.Add(chaveDedup))
                    {
                        resultado.IgnoradosDuplicadosPlanilha++;
                        continue;
                    }

                    // Se já existir lançamento no Contas a Receber com o mesmo Nº Documento, ignora
                    if (docsExistentes.Contains(idPedido))
                    {
                        resultado.IgnoradosJaExistentes++;
                        continue;
                    }

                    // Se já existir lançamento no Caixa com o mesmo Nº Documento, ignora
                    if (docsExistentesNoCaixa.Contains(idPedido))
                    {
                        resultado.IgnoradosJaNoCaixa++;
                        continue;
                    }

                    string dataEnvioTexto = ObterCelula(row, idxDataEnvio).Trim();
                    if (!TryParseDataExcel(dataEnvioTexto, out DateTime dataLancamento))
                    {
                        resultado.IgnoradosSemDataEnvio++;
                        continue;
                    }

                    // Valor Liquido = Valor Total - TCM - TSL - 0,40 - (10% do Valor Total)
                    decimal valorLiquido = Math.Round(
                        valorTotal - tcm - tsl - 0.40m - (valorTotal * 0.10m),
                        2,
                        MidpointRounding.AwayFromZero);

                    DateTime dataVencimento = dataLancamento.Date.AddDays(IntervaloDiasPadrao);
                    string loteUuid = Guid.NewGuid().ToString();
                    string contaPRUuid = Guid.NewGuid().ToString();
                    string numeroDoc = idPedido.Length > 35 ? idPedido.Substring(0, 35) : idPedido;
                    string descricao = $"Pedido {idPedido}";
                    if (descricao.Length > 150)
                        descricao = descricao.Substring(0, 150);

                    var novaConta = new ContaPR
                    {
                        ContasPRUuid = contaPRUuid,
                        LoteUuid = loteUuid,
                        Tipo = "R",
                        UsuarioUuid = usuarioUuid,
                        ContaUuid = contaShopee.ContaUuid,
                        CategoriaUuid = categoriaShopee.CategoriaUuid,
                        EntidadeUuid = entidadeShopee.EntidadeUuid,
                        Descricao = descricao,
                        NumeroDocumento = numeroDoc,
                        DataLancamento = dataLancamento.Date,
                        DataVencimento = dataVencimento,
                        ValorBase = valorLiquido,
                        ModoParcelamento = "R",
                        NumeroParcela = 1,
                        TotalParcelas = 1,
                        IntervaloDias = IntervaloDiasPadrao,
                        Valor = valorLiquido,
                        Multa = 0m,
                        Juro = 0m,
                        Acrescimo = 0m,
                        Desconto = 0m,
                        ValorPago = 0m,
                        DataPagamento = null,
                        LancamentoBaixaUuid = null,
                        ContaSobraUuid = null,
                        CriadoEm = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };

                    db.Set<ContaPR>().Add(novaConta);

                    if (possuiTabelaParcelas)
                    {
                        db.Set<ContaPRParcela>().Add(new ContaPRParcela
                        {
                            ParcelaUuid = Guid.NewGuid().ToString(),
                            LoteUuid = loteUuid,
                            ContasPRUuid = contaPRUuid,
                            NumeroParcela = 1,
                            TotalParcelas = 1,
                            ModoParcelamento = "R",
                            IntervaloDias = IntervaloDiasPadrao,
                            ValorBase = valorLiquido,
                            DataVencimento = dataVencimento,
                            ValorParcela = valorLiquido,
                            NumeroDocumento = numeroDoc,
                            CriadoEm = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        });
                    }

                    docsExistentes.Add(idPedido);
                    resultado.Importados++;
                    resultado.TotalValorLiquidoImportado += valorLiquido;
                }

                db.SaveChanges();
                trans.Commit();
            }
            catch
            {
                trans.Rollback();
                throw;
            }

            return resultado;
        }

        private static string ObterUsuarioUuidLocal(AppDbContext db)
        {
            string? u = db.Set<ContaPR>()
                .AsNoTracking()
                .Where(c => c.UsuarioUuid != null && c.UsuarioUuid != "")
                .Select(c => c.UsuarioUuid)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(u))
                return u;

            u = db.Set<LancamentoConta>()
                .AsNoTracking()
                .Where(l => l.UsuarioUuid != null && l.UsuarioUuid != "")
                .Select(l => l.UsuarioUuid)
                .FirstOrDefault();

            return u ?? string.Empty;
        }

        // =====================================================================
        // LEITOR XLSX NATIVO (ZIP + XML — ZERO DEPENDÊNCIAS NUGET)
        // =====================================================================

        private static List<Dictionary<int, string>> LerLinhasXlsx(string caminhoArquivo)
        {
            using var fs = new FileStream(caminhoArquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

            // 1. Lê sharedStrings.xml se existir (arquivos salvos no Excel)
            var sharedStrings = new List<string>();
            var entryShared = zip.GetEntry("xl/sharedStrings.xml");
            if (entryShared != null)
            {
                using var sr = entryShared.Open();
                var docShared = XDocument.Load(sr);
                XNamespace ns = docShared.Root?.Name.Namespace ?? XNamespace.None;

                foreach (var si in docShared.Descendants(ns + "si"))
                {
                    var sb = new StringBuilder();
                    foreach (var t in si.Descendants(ns + "t"))
                        sb.Append(t.Value);
                    sharedStrings.Add(sb.ToString());
                }
            }

            // 2. Resolve o caminho real da aba (ex.: xl/worksheets/sheet2.xml na Shopee)
            string caminhoSheet = ResolverCaminhoPrimeiraAba(zip);
            var entrySheet = zip.GetEntry(caminhoSheet)
                ?? throw new InvalidOperationException($"Aba da planilha não encontrada ({caminhoSheet}).");

            var linhas = new List<Dictionary<int, string>>();
            using (var streamSheet = entrySheet.Open())
            {
                var docSheet = XDocument.Load(streamSheet);
                XNamespace ns = docSheet.Root?.Name.Namespace ?? XNamespace.None;

                foreach (var rowElem in docSheet.Descendants(ns + "sheetData").Elements(ns + "row"))
                {
                    var dict = new Dictionary<int, string>();
                    int colSequencial = 0;

                    foreach (var cElem in rowElem.Elements(ns + "c"))
                    {
                        string? refCelula = cElem.Attribute("r")?.Value;
                        int colIndex = !string.IsNullOrWhiteSpace(refCelula)
                            ? ExtrairIndiceColuna(refCelula)
                            : colSequencial;

                        colSequencial = colIndex + 1;

                        string tipo = cElem.Attribute("t")?.Value ?? string.Empty;
                        string valor;

                        if (tipo == "inlineStr")
                        {
                            var sb = new StringBuilder();
                            foreach (var t in cElem.Descendants(ns + "t"))
                                sb.Append(t.Value);
                            valor = sb.ToString();
                        }
                        else if (tipo == "s")
                        {
                            string idxTexto = cElem.Element(ns + "v")?.Value ?? string.Empty;
                            valor = int.TryParse(idxTexto, out int idx) && idx >= 0 && idx < sharedStrings.Count
                                ? sharedStrings[idx]
                                : string.Empty;
                        }
                        else
                        {
                            valor = cElem.Element(ns + "v")?.Value ?? string.Empty;
                        }

                        dict[colIndex] = valor;
                    }

                    if (dict.Count > 0)
                        linhas.Add(dict);
                }
            }

            return linhas;
        }

        private static string ResolverCaminhoPrimeiraAba(ZipArchive zip)
        {
            var entryWb = zip.GetEntry("xl/workbook.xml");
            var entryRels = zip.GetEntry("xl/_rels/workbook.xml.rels");

            if (entryWb != null && entryRels != null)
            {
                XDocument docWb;
                using (var s = entryWb.Open()) docWb = XDocument.Load(s);

                XDocument docRels;
                using (var s = entryRels.Open()) docRels = XDocument.Load(s);

                XNamespace nsWb = docWb.Root?.Name.Namespace ?? XNamespace.None;
                XNamespace nsRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                XNamespace nsPkgRel = docRels.Root?.Name.Namespace ?? XNamespace.None;

                var sheets = docWb.Descendants(nsWb + "sheet").ToList();
                var sheetAlvo = sheets.FirstOrDefault(s =>
                    string.Equals(s.Attribute("name")?.Value, "orders", StringComparison.OrdinalIgnoreCase))
                    ?? sheets.FirstOrDefault();

                string? rId = sheetAlvo?.Attribute(nsRel + "id")?.Value;
                if (!string.IsNullOrWhiteSpace(rId))
                {
                    var rel = docRels.Descendants(nsPkgRel + "Relationship")
                        .FirstOrDefault(r => string.Equals(r.Attribute("Id")?.Value, rId, StringComparison.OrdinalIgnoreCase));

                    string? target = rel?.Attribute("Target")?.Value;
                    if (!string.IsNullOrWhiteSpace(target))
                    {
                        target = target.TrimStart('/');
                        if (!target.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
                            target = "xl/" + target;
                        if (zip.GetEntry(target) != null)
                            return target;
                    }
                }
            }

            var fallback = zip.Entries.FirstOrDefault(e =>
                e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) &&
                e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));

            return fallback?.FullName ?? "xl/worksheets/sheet1.xml";
        }

        private static int ExtrairIndiceColuna(string referencia)
        {
            int indice = 0;
            foreach (char ch in referencia)
            {
                if (ch >= 'A' && ch <= 'Z')
                    indice = (indice * 26) + (ch - 'A' + 1);
                else if (ch >= 'a' && ch <= 'z')
                    indice = (indice * 26) + (ch - 'a' + 1);
                else
                    break;
            }
            return Math.Max(0, indice - 1);
        }

        private static int LocalizarColuna(Dictionary<int, string> cabecalho, params string[] nomesPossiveis)
        {
            var alvos = nomesPossiveis.Select(Normalizar).ToList();

            foreach (var kv in cabecalho)
            {
                string colNorm = Normalizar(kv.Value);
                if (alvos.Any(a => colNorm == a))
                    return kv.Key;
            }

            foreach (var kv in cabecalho)
            {
                string colNorm = Normalizar(kv.Value);
                if (alvos.Any(a => colNorm.Contains(a)))
                    return kv.Key;
            }

            return -1;
        }

        private static string ObterCelula(Dictionary<int, string> linha, int indice) =>
            linha.TryGetValue(indice, out string? v) ? v : string.Empty;

        private static decimal ParseDecimal(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return 0m;
            string limpo = texto.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();

            if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal valInv))
                return valInv;

            if (decimal.TryParse(limpo, NumberStyles.Any, _culturaPtBr, out decimal valPt))
                return valPt;

            return 0m;
        }

        private static bool TryParseDataExcel(string texto, out DateTime data)
        {
            data = DateTime.Today;
            if (string.IsNullOrWhiteSpace(texto)) return false;

            string[] formatos =
            {
                "yyyy-MM-dd HH:mm",
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-MM-dd",
                "dd/MM/yyyy HH:mm",
                "dd/MM/yyyy HH:mm:ss",
                "dd/MM/yyyy"
            };

            if (DateTime.TryParseExact(texto, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out data))
                return true;

            if (DateTime.TryParse(texto, _culturaPtBr, DateTimeStyles.None, out data))
                return true;

            // Caso o arquivo tenha sido salvo no Excel convertendo data para número serial
            if (double.TryParse(texto, NumberStyles.Any, CultureInfo.InvariantCulture, out double serial) &&
                serial > 20000 && serial < 90000)
            {
                data = DateTime.FromOADate(serial);
                return true;
            }

            return false;
        }

        private static bool TextoIgual(string? a, string? b) =>
            string.Equals(Normalizar(a), Normalizar(b), StringComparison.Ordinal);

        private static string Normalizar(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return string.Empty;

            string formD = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            foreach (char c in formD)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}