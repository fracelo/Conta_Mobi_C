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
    public class ResultadoImportacaoBaixaShopee
    {
        public int TotalLinhasTabela { get; set; }
        public int IgnoradosNaoEntrada { get; set; }
        public int BaixadosContasReceber { get; set; }
        public int BaixadosComAcrescimo { get; set; }
        public int BaixadosComDesconto { get; set; }
        public int IgnoradosJaBaixados { get; set; }
        public int LancadosDiretoContaCorrente { get; set; }
        public int IgnoradosJaLancadosContaCorrente { get; set; }
        public decimal TotalValorBaixado { get; set; }
        public decimal TotalValorLancadoDireto { get; set; }
    }

    public static class ImportacaoBaixaShopeeService
    {
        private static readonly CultureInfo _culturaPtBr = new("pt-BR");

        private const string NomeContaShopeePadrao = "Shopee Interno";
        private const string NomeCategoriaShopee = "Vendas Shopee";
        private const string NomeEntidadeShopee = "Shopee";

        public static ResultadoImportacaoBaixaShopee ImportarBaixasXlsx(string caminhoArquivo)
        {
            if (string.IsNullOrWhiteSpace(caminhoArquivo) || !File.Exists(caminhoArquivo))
                throw new FileNotFoundException("Arquivo XLSX não encontrado.", caminhoArquivo);

            ContasPRBaixaService.GarantirColunasBaixa();

            var linhas = LerLinhasXlsx(caminhoArquivo);
            if (linhas.Count == 0)
                throw new InvalidOperationException("A planilha está vazia.");

            // Localiza dinamicamente a linha onde começa a tabela de transações
            int linhaCabecalho = -1;
            int idxData = -1, idxDescricao = -1, idxIdPedido = -1, idxDirecao = -1, idxValor = -1;

            for (int i = 0; i < linhas.Count; i++)
            {
                var row = linhas[i];
                int cData = LocalizarColuna(row, "Data");
                int cDesc = LocalizarColuna(row, "Descrição", "Descricao");
                int cId = LocalizarColuna(row, "ID do pedido", "ID do Pedido");
                int cDir = LocalizarColuna(row, "Direção do dinheiro", "Direcao do dinheiro");
                int cVal = LocalizarColuna(row, "Valor");

                if (cData >= 0 && cDesc >= 0 && cId >= 0 && cDir >= 0 && cVal >= 0)
                {
                    linhaCabecalho = i;
                    idxData = cData;
                    idxDescricao = cDesc;
                    idxIdPedido = cId;
                    idxDirecao = cDir;
                    idxValor = cVal;
                    break;
                }
            }

            if (linhaCabecalho < 0)
            {
                throw new InvalidOperationException(
                    "Cabeçalho da tabela não encontrado na planilha.\n" +
                    "Verifique se o arquivo é o relatório de transações da carteira Shopee (.xlsx).");
            }

            using var db = new AppDbContext();

            // Cadastros fixos para fallback e para lançamentos diretos na Conta Corrente
            var contaPadrao = db.ContasCorrentes
                .AsNoTracking()
                .ToList()
                .FirstOrDefault(c => TextoIgual(c.Descricao, NomeContaShopeePadrao));

            if (contaPadrao == null)
                throw new InvalidOperationException($"Conta Corrente '{NomeContaShopeePadrao}' não encontrada no banco.");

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
                throw new InvalidOperationException($"Entidade '{NomeEntidadeShopee}' não encontrada no banco.");

            string usuarioUuid = ObterUsuarioUuidLocal(db);
            TransferenciaService.GarantirEstruturaTransferencia(usuarioUuid);

            // Carrega Contas a Receber existentes (agrupadas por NumeroDocumento)
            var contasReceber = db.Set<ContaPR>()
                .Where(c => c.Tipo == "R" && c.NumeroDocumento != null && c.NumeroDocumento != "")
                .ToList();

            var mapaContasReceber = contasReceber
                .GroupBy(c => c.NumeroDocumento!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(x => x.EstaQuitado ? 1 : 0).ThenBy(x => x.NumeroParcela).First(),
                    StringComparer.OrdinalIgnoreCase);

            // Carrega TODOS os números de documento já existentes no Lançamento de Contas (Caixa)
            var docsExistentesNoCaixa = new HashSet<string>(
                db.Set<LancamentoConta>()
                    .AsNoTracking()
                    .Where(l => l.NumeroDocumento != null && l.NumeroDocumento != "")
                    .Select(l => l.NumeroDocumento!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            // Guarda a menor data movimentada por conta para recalcular saldos diários uma única vez por conta
            var datasRecalculoPorConta = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            var resultado = new ResultadoImportacaoBaixaShopee();

            using var trans = db.Database.BeginTransaction();
            try
            {
                for (int i = linhaCabecalho + 1; i < linhas.Count; i++)
                {
                    var row = linhas[i];

                    string dataTexto = ObterCelula(row, idxData).Trim();
                    string direcao = ObterCelula(row, idxDirecao).Trim();

                    if (string.IsNullOrWhiteSpace(dataTexto) && string.IsNullOrWhiteSpace(direcao))
                        continue;

                    resultado.TotalLinhasTabela++;

                    // Considera somente Entrada
                    if (!TextoIgual(direcao, "Entrada"))
                    {
                        resultado.IgnoradosNaoEntrada++;
                        continue;
                    }

                    if (!TryParseDataExcel(dataTexto, out DateTime dataBaixa))
                        continue;

                    DateTime dataMov = dataBaixa.Date;
                    string idPedido = ObterCelula(row, idxIdPedido).Trim();
                    if (idPedido == "-") idPedido = string.Empty;

                    string descricaoRelatorio = LimparEspacos(ObterCelula(row, idxDescricao));
                    if (string.IsNullOrWhiteSpace(descricaoRelatorio))
                        descricaoRelatorio = string.IsNullOrWhiteSpace(idPedido) ? "Crédito Shopee" : $"Renda do pedido #{idPedido}";

                    if (descricaoRelatorio.Length > 150)
                        descricaoRelatorio = descricaoRelatorio.Substring(0, 150);

                    decimal valorRelatorio = Math.Round(Math.Abs(ParseDecimal(ObterCelula(row, idxValor))), 2, MidpointRounding.AwayFromZero);
                    string? docEfetivo = string.IsNullOrWhiteSpace(idPedido)
                        ? null
                        : (idPedido.Length > 35 ? idPedido.Substring(0, 35) : idPedido);

                    // 1. Confronta ID do pedido com NumeroDocumento no Contas a Receber
                    if (!string.IsNullOrWhiteSpace(docEfetivo) &&
                        mapaContasReceber.TryGetValue(docEfetivo, out var contaPR))
                    {
                        // Já baixado no Contas a Receber -> desconsidera
                        if (contaPR.EstaQuitado)
                        {
                            resultado.IgnoradosJaBaixados++;
                            continue;
                        }

                        // Já existe lançamento no Caixa com o mesmo Nº Documento -> não duplica
                        if (docsExistentesNoCaixa.Contains(docEfetivo))
                        {
                            resultado.IgnoradosJaLancadosContaCorrente++;
                            continue;
                        }

                        // Usa a conta cadastrada na própria Conta a Receber (fallback para Shopee Interno)
                        string contaDestinoUuid = !string.IsNullOrWhiteSpace(contaPR.ContaUuid)
                            ? contaPR.ContaUuid
                            : contaPadrao.ContaUuid;

                        string categoriaEfetiva = !string.IsNullOrWhiteSpace(contaPR.CategoriaUuid)
                            ? contaPR.CategoriaUuid
                            : categoriaShopee.CategoriaUuid;

                        string userEfetivo = !string.IsNullOrWhiteSpace(contaPR.UsuarioUuid)
                            ? contaPR.UsuarioUuid
                            : usuarioUuid;

                        // Calcula diferença: acréscimo se veio a maior, desconto se veio a menor
                        decimal diferenca = Math.Round(valorRelatorio - contaPR.Valor, 2, MidpointRounding.AwayFromZero);
                        decimal acrescimo = diferenca > 0m ? diferenca : 0m;
                        decimal desconto = diferenca < 0m ? Math.Abs(diferenca) : 0m;

                        if (acrescimo > 0m) resultado.BaixadosComAcrescimo++;
                        if (desconto > 0m) resultado.BaixadosComDesconto++;

                        var novoLancamento = new LancamentoConta
                        {
                            LancamentoUuid = Guid.NewGuid().ToString(),
                            UsuarioUuid = userEfetivo,
                            ContaUuid = contaDestinoUuid,
                            CategoriaUuid = categoriaEfetiva,
                            EntidadeUuid = contaPR.EntidadeUuid ?? entidadeShopee.EntidadeUuid,
                            DataLancamento = dataMov,
                            Descricao = descricaoRelatorio,
                            NumeroDocumento = docEfetivo,
                            Tipo = "C",
                            Valor = valorRelatorio,
                            Observacao = $"Baixa automática Shopee - Parc. {contaPR.NumeroParcela:D2}/{contaPR.TotalParcelas:D2}",
                            Conciliado = true,
                            DataConciliacao = dataMov,
                            CriadoEm = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        };

                        db.Set<LancamentoConta>().Add(novoLancamento);

                        contaPR.ContaUuid = contaDestinoUuid;
                        contaPR.Juro = 0m;
                        contaPR.Multa = 0m;
                        contaPR.Acrescimo = acrescimo;
                        contaPR.Desconto = desconto;
                        contaPR.ValorPago = valorRelatorio;
                        contaPR.DataPagamento = dataMov;
                        contaPR.LancamentoBaixaUuid = novoLancamento.LancamentoUuid;
                        contaPR.UpdatedAt = DateTime.UtcNow;

                        RegistrarDataRecalculo(datasRecalculoPorConta, contaDestinoUuid, dataMov);
                        docsExistentesNoCaixa.Add(docEfetivo);

                        resultado.BaixadosContasReceber++;
                        resultado.TotalValorBaixado += valorRelatorio;
                    }
                    else
                    {
                        // 2. Não localizado no Contas a Receber -> verifica duplicidade no Caixa antes de lançar
                        if (!string.IsNullOrWhiteSpace(docEfetivo) && docsExistentesNoCaixa.Contains(docEfetivo))
                        {
                            resultado.IgnoradosJaLancadosContaCorrente++;
                            continue;
                        }

                        var lancamentoDireto = new LancamentoConta
                        {
                            LancamentoUuid = Guid.NewGuid().ToString(),
                            UsuarioUuid = usuarioUuid,
                            ContaUuid = contaPadrao.ContaUuid,
                            CategoriaUuid = categoriaShopee.CategoriaUuid,
                            EntidadeUuid = entidadeShopee.EntidadeUuid,
                            DataLancamento = dataMov,
                            Descricao = descricaoRelatorio,
                            NumeroDocumento = docEfetivo,
                            Tipo = "C",
                            Valor = valorRelatorio,
                            Observacao = "Crédito Shopee importado direto (pedido não localizado no Contas a Receber)",
                            Conciliado = true,
                            DataConciliacao = dataMov,
                            CriadoEm = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        };

                        db.Set<LancamentoConta>().Add(lancamentoDireto);

                        RegistrarDataRecalculo(datasRecalculoPorConta, contaPadrao.ContaUuid, dataMov);
                        if (!string.IsNullOrWhiteSpace(docEfetivo))
                            docsExistentesNoCaixa.Add(docEfetivo);

                        resultado.LancadosDiretoContaCorrente++;
                        resultado.TotalValorLancadoDireto += valorRelatorio;
                    }
                }

                db.SaveChanges();

                // Recalcula saldos diários das contas afetadas
                foreach (var kv in datasRecalculoPorConta)
                {
                    TransferenciaService.RecalcularSaldosDiariosConta(db, kv.Key, kv.Value);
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

        private static void RegistrarDataRecalculo(Dictionary<string, DateTime> mapa, string contaUuid, DateTime data)
        {
            if (!mapa.TryGetValue(contaUuid, out DateTime atual) || data < atual)
                mapa[contaUuid] = data;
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

        private static string LimparEspacos(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
            var partes = texto.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", partes);
        }

        // =====================================================================
        // LEITOR XLSX NATIVO (ZIP + XML — ZERO DEPENDÊNCIAS NUGET)
        // =====================================================================

        private static List<Dictionary<int, string>> LerLinhasXlsx(string caminhoArquivo)
        {
            using var fs = new FileStream(caminhoArquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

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

            string caminhoSheet = ResolverCaminhoAbaRelatorio(zip);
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

        private static string ResolverCaminhoAbaRelatorio(ZipArchive zip)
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
                    string.Equals(s.Attribute("name")?.Value, "Transaction Report", StringComparison.OrdinalIgnoreCase))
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

        private static int LocalizarColuna(Dictionary<int, string> linha, params string[] nomesPossiveis)
        {
            var alvos = nomesPossiveis.Select(Normalizar).ToList();

            foreach (var kv in linha)
            {
                string colNorm = Normalizar(kv.Value);
                if (alvos.Any(a => colNorm == a))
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
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-MM-dd HH:mm",
                "yyyy-MM-dd",
                "dd/MM/yyyy HH:mm:ss",
                "dd/MM/yyyy HH:mm",
                "dd/MM/yyyy"
            };

            if (DateTime.TryParseExact(texto, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out data))
                return true;

            if (DateTime.TryParse(texto, _culturaPtBr, DateTimeStyles.None, out data))
                return true;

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