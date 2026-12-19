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
        public int ItensImportados { get; set; }
        public int ProdutosCriadosAutomaticamente { get; set; }
        public int ContasPRCriadas { get; set; }
        public int ContasPRJaExistentes { get; set; }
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

        private sealed class LinhaPedidoShopeeRaw
        {
            public string SkuPrincipal { get; set; } = string.Empty;
            public string NomeProduto { get; set; } = string.Empty;
            public decimal Quantidade { get; set; } = 1m;
            public decimal PrecoAcordado { get; set; }
            public decimal ValorTotal { get; set; }
            public decimal Tcm { get; set; }
            public decimal Tsl { get; set; }
            public string DataEnvioTexto { get; set; } = string.Empty;
        }

        public static ResultadoImportacaoShopee ImportarPlanilhaXlsx(string caminhoArquivo)
        {
            if (string.IsNullOrWhiteSpace(caminhoArquivo) || !File.Exists(caminhoArquivo))
                throw new FileNotFoundException("Arquivo XLSX não encontrado.", caminhoArquivo);

            ContasPRBaixaService.GarantirColunasBaixa();
            PedidoVendaService.GarantirTabelasPedidosVenda();

            var linhas = LerLinhasXlsx(caminhoArquivo);
            if (linhas.Count < 2)
                throw new InvalidOperationException("A planilha não possui dados suficientes para importação.");

            // Mapeia os índices das colunas pelo cabeçalho (linha 0)
            var cabecalho = linhas[0];
            int idxIdPedido = LocalizarColuna(cabecalho, "ID do pedido", "ID do Pedido");
            int idxStatus = LocalizarColuna(cabecalho, "Status do pedido", "Status");
            int idxDataEnvio = LocalizarColuna(cabecalho, "Data prevista de envio", "Data Prevista de Envio");
            int idxSkuPrincipal = LocalizarColuna(cabecalho,
                "Nº de referência do SKU principal",
                "N° de referência do SKU principal",
                "No de referencia do SKU principal",
                "Referência do SKU principal",
                "SKU principal");
            int idxPrecoAcordado = LocalizarColuna(cabecalho, "Preço acordado", "Preco acordado");
            int idxValorTotal = LocalizarColuna(cabecalho, "Valor Total");
            int idxTcm = LocalizarColuna(cabecalho, "Taxa de comissão líquida", "Taxa Comissao Liquida");
            int idxTsl = LocalizarColuna(cabecalho, "Taxa de serviço líquida", "Taxa de Servico Liquida");

            // Colunas opcionais para enriquecer os itens
            int idxQuantidade = LocalizarColuna(cabecalho, "Quantidade", "Qtd");
            int idxNomeProduto = LocalizarColuna(cabecalho, "Nome do Produto", "Nome do produto");

            if (idxIdPedido < 0 || idxStatus < 0 || idxDataEnvio < 0 ||
                idxSkuPrincipal < 0 || idxPrecoAcordado < 0 || idxValorTotal < 0 ||
                idxTcm < 0 || idxTsl < 0)
            {
                throw new InvalidOperationException(
                    "Colunas obrigatórias não encontradas na planilha.\n" +
                    "Verifique se o arquivo possui: ID do pedido, Status do pedido, Data prevista de envio, " +
                    "Nº de referência do SKU principal, Preço acordado, Valor Total, Taxa de comissão líquida e Taxa de serviço líquida.");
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

            // 2. Carrega pedidos externos já existentes na tabela pedidos_venda
            var pedidosExternosExistentes = new HashSet<string>(
                db.PedidosVenda
                    .AsNoTracking()
                    .Where(p => p.NrPedidoExterno != null && p.NrPedidoExterno != "")
                    .Select(p => p.NrPedidoExterno!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            // 3. Carrega títulos já lançados em Contas a Receber (NumeroDocumento -> ContasPRUuid)
            var contasPRExistentesPorDoc = db.Set<ContaPR>()
                .AsNoTracking()
                .Where(c => c.Tipo == "R" && c.NumeroDocumento != null && c.NumeroDocumento != "")
                .ToList()
                .GroupBy(c => c.NumeroDocumento!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().ContasPRUuid, StringComparer.OrdinalIgnoreCase);

            // 4. Carrega números de documento já existentes no Lançamento de Contas (Caixa)
            var docsExistentesNoCaixa = new HashSet<string>(
                db.Set<LancamentoConta>()
                    .AsNoTracking()
                    .Where(l => l.NumeroDocumento != null && l.NumeroDocumento != "")
                    .Select(l => l.NumeroDocumento!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            // 5. Índice de produtos cadastrados por Código Interno e Descrição
            var produtosPorCodigoInterno = new Dictionary<string, Produto>(StringComparer.OrdinalIgnoreCase);
            var produtosPorDescricao = new Dictionary<string, Produto>(StringComparer.OrdinalIgnoreCase);

            foreach (var prod in db.Produtos.AsNoTracking().ToList())
            {
                if (!string.IsNullOrWhiteSpace(prod.CodigoInterno))
                {
                    string cod = prod.CodigoInterno.Trim();
                    if (!produtosPorCodigoInterno.ContainsKey(cod))
                        produtosPorCodigoInterno[cod] = prod;
                }

                if (!string.IsNullOrWhiteSpace(prod.Descricao))
                {
                    string descNorm = Normalizar(prod.Descricao);
                    if (!produtosPorDescricao.ContainsKey(descNorm))
                        produtosPorDescricao[descNorm] = prod;
                }
            }

            bool possuiTabelaParcelas = db.Model.FindEntityType(typeof(ContaPRParcela)) != null;

            var resultado = new ResultadoImportacaoShopee
            {
                TotalLinhasPlanilha = linhas.Count - 1
            };

            // 6. Agrupa todas as linhas válidas pelo ID do Pedido
            var pedidosAgrupados = new Dictionary<string, List<LinhaPedidoShopeeRaw>>(StringComparer.OrdinalIgnoreCase);
            var ordemPedidos = new List<string>();

            for (int i = 1; i < linhas.Count; i++)
            {
                var row = linhas[i];

                string idPedido = ObterCelula(row, idxIdPedido).Trim();
                if (string.IsNullOrWhiteSpace(idPedido))
                    continue;

                string status = ObterCelula(row, idxStatus).Trim();
                string statusNorm = Normalizar(status);

                if (statusNorm.Contains("cancelado") || statusNorm.Contains("nao pago"))
                {
                    resultado.IgnoradosPorStatus++;
                    continue;
                }

                decimal qtd = idxQuantidade >= 0 ? ParseDecimal(ObterCelula(row, idxQuantidade)) : 1m;
                if (qtd <= 0m) qtd = 1m;

                var itemRaw = new LinhaPedidoShopeeRaw
                {
                    SkuPrincipal = ObterCelula(row, idxSkuPrincipal).Trim(),
                    NomeProduto = idxNomeProduto >= 0 ? ObterCelula(row, idxNomeProduto).Trim() : string.Empty,
                    Quantidade = qtd,
                    PrecoAcordado = ParseDecimal(ObterCelula(row, idxPrecoAcordado)),
                    ValorTotal = ParseDecimal(ObterCelula(row, idxValorTotal)),
                    Tcm = ParseDecimal(ObterCelula(row, idxTcm)),
                    Tsl = ParseDecimal(ObterCelula(row, idxTsl)),
                    DataEnvioTexto = ObterCelula(row, idxDataEnvio).Trim()
                };

                if (!pedidosAgrupados.TryGetValue(idPedido, out var listaItens))
                {
                    listaItens = new List<LinhaPedidoShopeeRaw>();
                    pedidosAgrupados[idPedido] = listaItens;
                    ordemPedidos.Add(idPedido);
                }
                else
                {
                    resultado.IgnoradosDuplicadosPlanilha++;
                }

                listaItens.Add(itemRaw);
            }

            using var trans = db.Database.BeginTransaction();
            try
            {
                foreach (string idPedido in ordemPedidos)
                {
                    var linhasPedido = pedidosAgrupados[idPedido];

                    // Evita duplicidade na tabela pedidos_venda pelo NrPedidoExterno
                    if (pedidosExternosExistentes.Contains(idPedido))
                    {
                        resultado.IgnoradosJaExistentes++;
                        continue;
                    }

                    // Obtém a primeira data prevista de envio válida do pedido
                    DateTime dataEmissao = default;
                    bool encontrouData = false;
                    foreach (var l in linhasPedido)
                    {
                        if (TryParseDataExcel(l.DataEnvioTexto, out DateTime dt))
                        {
                            dataEmissao = dt.Date;
                            encontrouData = true;
                            break;
                        }
                    }

                    if (!encontrouData)
                    {
                        resultado.IgnoradosSemDataEnvio++;
                        continue;
                    }

                    string pedidoVendaUuid = Guid.NewGuid().ToString();
                    var itensGerados = MontarItensPedidoShopee(
                        db,
                        pedidoVendaUuid,
                        usuarioUuid,
                        linhasPedido,
                        produtosPorCodigoInterno,
                        produtosPorDescricao,
                        resultado);

                    if (itensGerados.Count == 0)
                        continue;

                    decimal totalVendaPedido = Math.Round(itensGerados.Sum(x => x.ValorVenda * x.Quantidade), 2, MidpointRounding.AwayFromZero);
                    decimal totalDescontosPedido = Math.Round(itensGerados.Sum(x => x.Descontos), 2, MidpointRounding.AwayFromZero);
                    decimal totalAcrescimosPedido = Math.Round(itensGerados.Sum(x => x.Acrescimos), 2, MidpointRounding.AwayFromZero);
                    decimal valorLiquidoPedido = Math.Round(itensGerados.Sum(x => x.ValorLiquido), 2, MidpointRounding.AwayFromZero);

                    string nrPedidoExterno = idPedido.Length > 50 ? idPedido.Substring(0, 50) : idPedido;
                    string numeroDoc = idPedido.Length > 35 ? idPedido.Substring(0, 35) : idPedido;
                    string descricaoPedido = $"Pedido {idPedido}";
                    if (descricaoPedido.Length > 150)
                        descricaoPedido = descricaoPedido.Substring(0, 150);

                    string? contaPRVinculadaUuid = null;

                    // Verifica se já existe no Contas a Receber ou no Caixa para não duplicar o financeiro
                    if (contasPRExistentesPorDoc.TryGetValue(idPedido, out string? existentePRUuid))
                    {
                        contaPRVinculadaUuid = existentePRUuid;
                        resultado.ContasPRJaExistentes++;
                    }
                    else if (docsExistentesNoCaixa.Contains(idPedido))
                    {
                        resultado.IgnoradosJaNoCaixa++;
                    }
                    else
                    {
                        DateTime dataVencimento = dataEmissao.AddDays(IntervaloDiasPadrao);
                        string loteUuid = Guid.NewGuid().ToString();
                        string contaPRUuid = Guid.NewGuid().ToString();

                        var novaConta = new ContaPR
                        {
                            ContasPRUuid = contaPRUuid,
                            LoteUuid = loteUuid,
                            Tipo = "R",
                            UsuarioUuid = usuarioUuid,
                            ContaUuid = contaShopee.ContaUuid,
                            CategoriaUuid = categoriaShopee.CategoriaUuid,
                            EntidadeUuid = entidadeShopee.EntidadeUuid,
                            Descricao = descricaoPedido,
                            NumeroDocumento = numeroDoc,
                            DataLancamento = dataEmissao,
                            DataVencimento = dataVencimento,
                            ValorBase = valorLiquidoPedido,
                            ModoParcelamento = "R",
                            NumeroParcela = 1,
                            TotalParcelas = 1,
                            IntervaloDias = IntervaloDiasPadrao,
                            Valor = valorLiquidoPedido,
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
                                ValorBase = valorLiquidoPedido,
                                DataVencimento = dataVencimento,
                                ValorParcela = valorLiquidoPedido,
                                NumeroDocumento = numeroDoc,
                                CriadoEm = DateTime.UtcNow,
                                UpdatedAt = DateTime.UtcNow
                            });
                        }

                        contaPRVinculadaUuid = contaPRUuid;
                        contasPRExistentesPorDoc[idPedido] = contaPRUuid;
                        resultado.ContasPRCriadas++;
                    }

                    var novoPedido = new PedidoVenda
                    {
                        PedidoVendaUuid = pedidoVendaUuid,
                        UsuarioUuid = usuarioUuid,
                        NrPedidoExterno = nrPedidoExterno,
                        DataEmissao = dataEmissao,
                        EntidadeUuid = entidadeShopee.EntidadeUuid,
                        IntermediarioUuid = entidadeShopee.EntidadeUuid,
                        Descricao = descricaoPedido,
                        TotalVenda = totalVendaPedido,
                        TotalDescontos = totalDescontosPedido,
                        TotalAcrescimos = totalAcrescimosPedido,
                        ValorLiquido = valorLiquidoPedido,
                        PrazoPagamentoDias = IntervaloDiasPadrao,
                        CategoriaUuid = categoriaShopee.CategoriaUuid,
                        ContaUuid = contaShopee.ContaUuid,
                        ContasPRUuid = contaPRVinculadaUuid,
                        CriadoEm = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };

                    db.PedidosVenda.Add(novoPedido);
                    foreach (var itemPedido in itensGerados)
                    {
                        db.PedidosVendaItens.Add(itemPedido);
                    }

                    pedidosExternosExistentes.Add(idPedido);
                    resultado.Importados++;
                    resultado.ItensImportados += itensGerados.Count;
                    resultado.TotalValorLiquidoImportado += valorLiquidoPedido;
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

        private static List<PedidoVendaItem> MontarItensPedidoShopee(
            AppDbContext db,
            string pedidoVendaUuid,
            string usuarioUuid,
            List<LinhaPedidoShopeeRaw> linhasPedido,
            Dictionary<string, Produto> produtosPorCodigoInterno,
            Dictionary<string, Produto> produtosPorDescricao,
            ResultadoImportacaoShopee resultado)
        {
            int n = linhasPedido.Count;
            var brutosItens = new decimal[n];
            var precosUnitarios = new decimal[n];

            for (int idx = 0; idx < n; idx++)
            {
                var l = linhasPedido[idx];
                decimal preco = l.PrecoAcordado > 0m
                    ? l.PrecoAcordado
                    : (l.Quantidade > 0m ? Math.Round(l.ValorTotal / l.Quantidade, 2, MidpointRounding.AwayFromZero) : l.ValorTotal);

                precosUnitarios[idx] = Math.Round(Math.Max(0m, preco), 2, MidpointRounding.AwayFromZero);
                brutosItens[idx] = Math.Round(precosUnitarios[idx] * l.Quantidade, 2, MidpointRounding.AwayFromZero);
            }

            decimal somaBrutoItens = brutosItens.Sum();

            bool mesmoValorTotalEmTodas = n > 1 &&
                linhasPedido.Select(x => Math.Round(x.ValorTotal, 2)).Distinct().Count() == 1;

            bool mesmasTaxasEmTodas = n > 1 &&
                linhasPedido.Select(x => (Math.Round(x.Tcm, 2), Math.Round(x.Tsl, 2))).Distinct().Count() == 1;

            // Define os pesos proporcionais de cada item para rateio de taxas do pedido
            var pesos = new decimal[n];
            for (int idx = 0; idx < n; idx++)
            {
                pesos[idx] = somaBrutoItens > 0m ? (brutosItens[idx] / somaBrutoItens) : (1m / n);
            }

            // Calcula baseCalculo, TCM, TSL e taxa fixa de R$ 0,40 por item garantindo fechamento exato dos centavos
            var basesCalculo = new decimal[n];
            var tcms = new decimal[n];
            var tsls = new decimal[n];
            var taxasFixas = new decimal[n];

            if (n == 1)
            {
                basesCalculo[0] = linhasPedido[0].ValorTotal > 0m ? linhasPedido[0].ValorTotal : brutosItens[0];
                tcms[0] = linhasPedido[0].Tcm;
                tsls[0] = linhasPedido[0].Tsl;
                taxasFixas[0] = 0.40m;
            }
            else if (mesmoValorTotalEmTodas)
            {
                decimal totalPedido = linhasPedido[0].ValorTotal;
                decimal tcmPedido = linhasPedido[0].Tcm;
                decimal tslPedido = linhasPedido[0].Tsl;

                decimal acumBase = 0m;
                decimal acumTcm = 0m;
                decimal acumTsl = 0m;
                decimal acumFixa = 0m;

                for (int idx = 0; idx < n; idx++)
                {
                    if (idx < n - 1)
                    {
                        basesCalculo[idx] = Math.Round(totalPedido * pesos[idx], 2, MidpointRounding.AwayFromZero);
                        tcms[idx] = mesmasTaxasEmTodas
                            ? Math.Round(tcmPedido * pesos[idx], 2, MidpointRounding.AwayFromZero)
                            : linhasPedido[idx].Tcm;
                        tsls[idx] = mesmasTaxasEmTodas
                            ? Math.Round(tslPedido * pesos[idx], 2, MidpointRounding.AwayFromZero)
                            : linhasPedido[idx].Tsl;
                        taxasFixas[idx] = Math.Round(0.40m * pesos[idx], 2, MidpointRounding.AwayFromZero);

                        acumBase += basesCalculo[idx];
                        acumTcm += tcms[idx];
                        acumTsl += tsls[idx];
                        acumFixa += taxasFixas[idx];
                    }
                    else
                    {
                        basesCalculo[idx] = Math.Round(totalPedido - acumBase, 2, MidpointRounding.AwayFromZero);
                        tcms[idx] = mesmasTaxasEmTodas
                            ? Math.Round(tcmPedido - acumTcm, 2, MidpointRounding.AwayFromZero)
                            : linhasPedido[idx].Tcm;
                        tsls[idx] = mesmasTaxasEmTodas
                            ? Math.Round(tslPedido - acumTsl, 2, MidpointRounding.AwayFromZero)
                            : linhasPedido[idx].Tsl;
                        taxasFixas[idx] = Math.Round(0.40m - acumFixa, 2, MidpointRounding.AwayFromZero);
                    }
                }
            }
            else
            {
                // Cada linha já traz o Valor Total individual daquele produto
                decimal acumFixa = 0m;
                for (int idx = 0; idx < n; idx++)
                {
                    basesCalculo[idx] = linhasPedido[idx].ValorTotal > 0m ? linhasPedido[idx].ValorTotal : brutosItens[idx];
                    tcms[idx] = linhasPedido[idx].Tcm;
                    tsls[idx] = linhasPedido[idx].Tsl;

                    if (idx < n - 1)
                    {
                        taxasFixas[idx] = Math.Round(0.40m * pesos[idx], 2, MidpointRounding.AwayFromZero);
                        acumFixa += taxasFixas[idx];
                    }
                    else
                    {
                        taxasFixas[idx] = Math.Round(0.40m - acumFixa, 2, MidpointRounding.AwayFromZero);
                    }
                }
            }

            var itens = new List<PedidoVendaItem>(n);

            for (int idx = 0; idx < n; idx++)
            {
                var l = linhasPedido[idx];
                var produto = ResolverOuCriarProduto(
                    db,
                    usuarioUuid,
                    l.SkuPrincipal,
                    l.NomeProduto,
                    precosUnitarios[idx],
                    produtosPorCodigoInterno,
                    produtosPorDescricao,
                    resultado);

                // Valor Liquido = Base - TCM - TSL - TaxaFixaRateada - (10% da Base)
                decimal valorLiquidoItem = Math.Round(
                    basesCalculo[idx] - tcms[idx] - tsls[idx] - taxasFixas[idx] - (basesCalculo[idx] * 0.10m),
                    2,
                    MidpointRounding.AwayFromZero);

                if (valorLiquidoItem < 0m)
                    valorLiquidoItem = 0m;

                // Diferença entre o bruto (Preço acordado * Qtd) e o líquido vai como Desconto (ou Acréscimo se negativo)
                decimal diferenca = Math.Round(brutosItens[idx] - valorLiquidoItem, 2, MidpointRounding.AwayFromZero);
                decimal descontos = diferenca >= 0m ? diferenca : 0m;
                decimal acrescimos = diferenca < 0m ? Math.Abs(diferenca) : 0m;

                itens.Add(new PedidoVendaItem
                {
                    PedidoVendaItemUuid = Guid.NewGuid().ToString(),
                    PedidoVendaUuid = pedidoVendaUuid,
                    UsuarioUuid = usuarioUuid,
                    ProdutoUuid = produto.ProdutoUuid,
                    Quantidade = Math.Round(l.Quantidade, 3, MidpointRounding.AwayFromZero),
                    ValorVenda = precosUnitarios[idx],
                    Descontos = descontos,
                    Acrescimos = acrescimos,
                    ValorLiquido = valorLiquidoItem,
                    DataCadastro = DateTime.Today
                });
            }

            return itens;
        }

        private static Produto ResolverOuCriarProduto(
            AppDbContext db,
            string usuarioUuid,
            string skuPrincipal,
            string nomeProduto,
            decimal precoAcordado,
            Dictionary<string, Produto> produtosPorCodigoInterno,
            Dictionary<string, Produto> produtosPorDescricao,
            ResultadoImportacaoShopee resultado)
        {
            string skuLimpo = (skuPrincipal ?? string.Empty).Trim();
            bool skuValido = !string.IsNullOrWhiteSpace(skuLimpo) && skuLimpo != "-";

            // 1. Busca pelo Código Interno (correspondente a 'Nº de referência do SKU principal')
            if (skuValido && produtosPorCodigoInterno.TryGetValue(skuLimpo, out Produto? prodPorSku))
                return prodPorSku;

            // 2. Fallback: busca pela descrição do produto caso o SKU no anúncio seja '-'
            if (!string.IsNullOrWhiteSpace(nomeProduto))
            {
                string descNorm = Normalizar(nomeProduto);
                if (produtosPorDescricao.TryGetValue(descNorm, out Produto? prodPorDesc))
                    return prodPorDesc;
            }

            // 3. Caso ainda não exista no cadastro, cria automaticamente para não quebrar a FK
            string? codInternoNovo = skuValido
                ? (skuLimpo.Length > 20 ? skuLimpo.Substring(0, 20) : skuLimpo)
                : null;

            if (codInternoNovo != null && produtosPorCodigoInterno.ContainsKey(codInternoNovo))
                codInternoNovo = null;

            string descricaoNova = !string.IsNullOrWhiteSpace(nomeProduto)
                ? nomeProduto.Trim()
                : (skuValido ? $"Produto Shopee {skuLimpo}" : "Produto Shopee Sem SKU");

            if (descricaoNova.Length > 120)
                descricaoNova = descricaoNova.Substring(0, 120);

            var novoProduto = new Produto
            {
                ProdutoUuid = Guid.NewGuid().ToString(),
                UsuarioUuid = usuarioUuid,
                CategoriaProUuid = null,
                CodigoBarras = null,
                CodigoInterno = codInternoNovo,
                CodigoExterno = null,
                Descricao = descricaoNova,
                ValorCompra = 0m,
                ValorVenda = precoAcordado,
                ValorLiquido = 0m,
                DataUpdate = DateTime.Today
            };

            db.Produtos.Add(novoProduto);

            if (!string.IsNullOrWhiteSpace(codInternoNovo))
                produtosPorCodigoInterno[codInternoNovo] = novoProduto;

            string novaDescNorm = Normalizar(descricaoNova);
            if (!produtosPorDescricao.ContainsKey(novaDescNorm))
                produtosPorDescricao[novaDescNorm] = novoProduto;

            resultado.ProdutosCriadosAutomaticamente++;
            return novoProduto;
        }

        private static string ObterUsuarioUuidLocal(AppDbContext db)
        {
            string? u = App.SupabaseClient?.Auth.CurrentUser?.Id;
            if (!string.IsNullOrWhiteSpace(u))
                return u;

            u = db.Set<ContaPR>()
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