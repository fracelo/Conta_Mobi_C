using ContaMobi.Data;
using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ContaMobi.Services
{
    public class ItemDashboardVenda
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        public int Posicao { get; set; }
        public string ProdutoUuid { get; set; } = string.Empty;
        public string CodigoInterno { get; set; } = "-";
        public string Descricao { get; set; } = string.Empty;
        public decimal QuantidadeVendida { get; set; }
        public decimal VendaBruta { get; set; }
        public decimal Descontos { get; set; }
        public decimal LiquidoVenda { get; set; }
        public decimal CustoUnitario { get; set; }
        public decimal CustoTotal { get; set; }
        public decimal Resultado { get; set; }

        public string PosicaoFormatada => $"{Posicao:00}";
        public string QuantidadeFormatada => QuantidadeVendida % 1m == 0m
            ? QuantidadeVendida.ToString("N0", _cultura)
            : QuantidadeVendida.ToString("N2", _cultura);

        public string VendaBrutaFormatada => VendaBruta.ToString("C2", _cultura);
        public string DescontosFormatado => Descontos.ToString("C2", _cultura);
        public string LiquidoVendaFormatado => LiquidoVenda.ToString("C2", _cultura);
        public string CustoTotalFormatado => CustoTotal.ToString("C2", _cultura);
        public string ResultadoFormatado => Resultado.ToString("C2", _cultura);
        public string ResultadoCor => Resultado >= 0m ? "#00FF66" : "#FF5555";
        public string CustoCor => CustoUnitario <= 0m ? "#FFAA00" : "#88CC99";
    }

    public class ResumoDashboardVendas
    {
        public DateTime DataInicio { get; set; }
        public DateTime DataFim { get; set; }
        public int QuantidadePedidos { get; set; }
        public decimal TotalItensVendidos { get; set; }
        public decimal TotalVendaBruta { get; set; }
        public decimal TotalDescontos { get; set; }
        public decimal TotalAcrescimos { get; set; }
        public decimal TotalLiquidoVendas { get; set; }
        public decimal TotalLiquidoJaRecebido { get; set; }
        public decimal TotalLiquidoAReceber { get; set; }
        public decimal TotalDespesaAds { get; set; }
        public int QuantidadeLancamentosAds { get; set; }
        public decimal TotalCustoProdutos { get; set; }
        public decimal ResultadoVendas { get; set; }
        public decimal MargemPercentual { get; set; }
        public int ProdutosSemCustoCadastrado { get; set; }
        public List<ItemDashboardVenda> ItensMaisVendidos { get; set; } = new();
    }

    public static class DashboardVendasService
    {
        public static ResumoDashboardVendas ObterAnalisePeriodo(DateTime dataInicio, DateTime dataFim)
        {
            PedidoVendaService.GarantirTabelasPedidosVenda();
            TransferenciaService.GarantirEstruturaTransferencia();

            DateTime ini = dataInicio.Date;
            DateTime fim = dataFim.Date.AddDays(1).AddTicks(-1);

            using var db = new AppDbContext();

            var pedidos = db.PedidosVenda
                .AsNoTracking()
                .Include(p => p.ContaPR)
                .Include(p => p.Itens)
                    .ThenInclude(i => i.Produto)
                .Where(p => p.DataEmissao >= ini && p.DataEmissao <= fim)
                .ToList();

            var todosItens = pedidos.SelectMany(p => p.Itens).ToList();

            decimal totalBruta = Math.Round(pedidos.Sum(p => p.TotalVenda), 2, MidpointRounding.AwayFromZero);
            decimal totalDescontos = Math.Round(pedidos.Sum(p => p.TotalDescontos), 2, MidpointRounding.AwayFromZero);
            decimal totalAcrescimos = Math.Round(pedidos.Sum(p => p.TotalAcrescimos), 2, MidpointRounding.AwayFromZero);
            decimal totalLiquido = Math.Round(pedidos.Sum(p => p.ValorLiquido), 2, MidpointRounding.AwayFromZero);

            decimal totalJaRecebido = Math.Round(
                pedidos.Where(p => p.ContaPR != null && p.ContaPR.EstaQuitado)
                       .Sum(p => p.ContaPR!.ValorPago > 0m ? p.ContaPR.ValorPago : p.ValorLiquido),
                2,
                MidpointRounding.AwayFromZero);

            decimal totalAReceber = Math.Max(0m, Math.Round(totalLiquido - totalJaRecebido, 2, MidpointRounding.AwayFromZero));

            // Soma lançamentos em Conta Corrente da categoria EMPRESA -> Recarga ADS no período
            var (totalDespesaAds, qtdLancamentosAds) = ObterDespesaAdsContaCorrente(db, ini, fim);

            // Agrupa os itens vendidos por produto para ranking e cálculo de custo
            var rankingBruto = todosItens
                .GroupBy(i => i.ProdutoUuid)
                .Select(g =>
                {
                    var primeiroProduto = g.First().Produto;
                    decimal qtd = Math.Round(g.Sum(x => x.Quantidade), 3, MidpointRounding.AwayFromZero);
                    decimal bruta = Math.Round(g.Sum(x => x.ValorVenda * x.Quantidade), 2, MidpointRounding.AwayFromZero);
                    decimal desc = Math.Round(g.Sum(x => x.Descontos), 2, MidpointRounding.AwayFromZero);
                    decimal liq = Math.Round(g.Sum(x => x.ValorLiquido), 2, MidpointRounding.AwayFromZero);
                    decimal custoUnit = primeiroProduto?.ValorCompra ?? 0m;
                    decimal custoTotal = Math.Round(qtd * custoUnit, 2, MidpointRounding.AwayFromZero);
                    decimal resultadoItem = Math.Round(liq - custoTotal, 2, MidpointRounding.AwayFromZero);

                    return new ItemDashboardVenda
                    {
                        ProdutoUuid = g.Key,
                        CodigoInterno = string.IsNullOrWhiteSpace(primeiroProduto?.CodigoInterno)
                            ? "-"
                            : primeiroProduto!.CodigoInterno!.Trim(),
                        Descricao = primeiroProduto?.Descricao ?? "(Produto removido)",
                        QuantidadeVendida = qtd,
                        VendaBruta = bruta,
                        Descontos = desc,
                        LiquidoVenda = liq,
                        CustoUnitario = custoUnit,
                        CustoTotal = custoTotal,
                        Resultado = resultadoItem
                    };
                })
                .OrderByDescending(x => x.QuantidadeVendida)
                .ThenByDescending(x => x.LiquidoVenda)
                .ToList();

            for (int i = 0; i < rankingBruto.Count; i++)
            {
                rankingBruto[i].Posicao = i + 1;
            }

            decimal totalCustoProdutos = Math.Round(rankingBruto.Sum(x => x.CustoTotal), 2, MidpointRounding.AwayFromZero);
            decimal resultadoVendas = Math.Round(totalLiquido - totalDespesaAds - totalCustoProdutos, 2, MidpointRounding.AwayFromZero);
            decimal margemPercentual = totalLiquido > 0m
                ? Math.Round((resultadoVendas / totalLiquido) * 100m, 1, MidpointRounding.AwayFromZero)
                : 0m;

            int semCusto = rankingBruto.Count(x => x.CustoUnitario <= 0m);

            return new ResumoDashboardVendas
            {
                DataInicio = dataInicio.Date,
                DataFim = dataFim.Date,
                QuantidadePedidos = pedidos.Count,
                TotalItensVendidos = Math.Round(todosItens.Sum(x => x.Quantidade), 2, MidpointRounding.AwayFromZero),
                TotalVendaBruta = totalBruta,
                TotalDescontos = totalDescontos,
                TotalAcrescimos = totalAcrescimos,
                TotalLiquidoVendas = totalLiquido,
                TotalLiquidoJaRecebido = totalJaRecebido,
                TotalLiquidoAReceber = totalAReceber,
                TotalDespesaAds = totalDespesaAds,
                QuantidadeLancamentosAds = qtdLancamentosAds,
                TotalCustoProdutos = totalCustoProdutos,
                ResultadoVendas = resultadoVendas,
                MargemPercentual = margemPercentual,
                ProdutosSemCustoCadastrado = semCusto,
                ItensMaisVendidos = rankingBruto
            };
        }

        private static (decimal Total, int Quantidade) ObterDespesaAdsContaCorrente(
            AppDbContext db, DateTime ini, DateTime fim)
        {
            var categorias = db.Categorias
                .AsNoTracking()
                .ToList();

            var categoriasMap = categorias
                .Where(c => !string.IsNullOrWhiteSpace(c.CategoriaUuid))
                .GroupBy(c => c.CategoriaUuid.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var categoriasAdsUuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var cat in categorias)
            {
                if (string.IsNullOrWhiteSpace(cat.CategoriaUuid) || string.IsNullOrWhiteSpace(cat.Descricao))
                    continue;

                bool ehRecargaAds = string.Equals(cat.Descricao.Trim(), "Recarga ADS", StringComparison.OrdinalIgnoreCase);
                if (!ehRecargaAds)
                    continue;

                if (!string.IsNullOrWhiteSpace(cat.PaiUuid) &&
                    categoriasMap.TryGetValue(cat.PaiUuid.Trim(), out var catPai) &&
                    !string.IsNullOrWhiteSpace(catPai.Descricao) &&
                    string.Equals(catPai.Descricao.Trim(), "EMPRESA", StringComparison.OrdinalIgnoreCase))
                {
                    categoriasAdsUuids.Add(cat.CategoriaUuid.Trim());
                }
            }

            if (categoriasAdsUuids.Count == 0)
                return (0m, 0);

            var lancamentosPeriodo = db.Set<LancamentoConta>()
                .AsNoTracking()
                .Where(l => l.DataLancamento >= ini &&
                            l.DataLancamento <= fim &&
                            l.Tipo == "D" &&
                            !string.IsNullOrEmpty(l.CategoriaUuid) &&
                            l.CategoriaUuid != TransferenciaService.CategoriaTransferenciaUuid &&
                            string.IsNullOrEmpty(l.TransferenciaUuid))
                .Select(l => new { l.CategoriaUuid, l.Valor })
                .ToList();

            var lancamentosAds = lancamentosPeriodo
                .Where(l => categoriasAdsUuids.Contains(l.CategoriaUuid.Trim()))
                .ToList();

            decimal total = Math.Round(
                lancamentosAds.Sum(l => Math.Abs(l.Valor)),
                2,
                MidpointRounding.AwayFromZero);

            return (total, lancamentosAds.Count);
        }
    }
}