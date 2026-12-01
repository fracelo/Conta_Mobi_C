using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ContaMobi.Data
{
    public enum ModoPagamentoFatura
    {
        Total = 0,
        ParcelamentoTotal = 1,
        ParcialManterNaFatura = 2,
        ParcialRolarProximoMes = 3,
        ParcialParcelarSaldo = 4
    }

    public class FaturaCartaoGridItem
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        public string FaturaUuid { get; set; } = string.Empty;
        public string CartaoUuid { get; set; } = string.Empty;
        public string NomeCartao { get; set; } = string.Empty;
        public string NomeBandeira { get; set; } = "-";
        public string CorCartaoHex { get; set; } = "#008552";

        public string MesAnoFatura { get; set; } = string.Empty;
        public string CompetenciaFormatada { get; set; } = string.Empty;
        public DateTime DataFechamento { get; set; }
        public DateTime VencimentoFatura { get; set; }

        public decimal TotalFatura { get; set; }
        public decimal TotalPago { get; set; }
        public decimal SaldoFatura { get; set; }
        public int QuantidadeLancamentos { get; set; }

        public string StatusFatura { get; set; } = "ABERTA";
        public string SituacaoExibicao { get; set; } = "ABERTA";
        public string SituacaoCor { get; set; } = "#3399FF";
        public string ClassificacaoCiclo { get; set; } = "ATUAL";
        public string ClassificacaoCor { get; set; } = "#00FF66";

        public bool EhFaturaAtual { get; set; }
        public bool EhFaturaAtrasada { get; set; }
        public bool EhFaturaFutura { get; set; }
        public bool PodePagar { get; set; }
        public string MotivoBloqueioPagamento { get; set; } = string.Empty;

        public string DataFechamentoFormatada => DataFechamento.ToString("dd/MM/yyyy");
        public string VencimentoFormatado => VencimentoFatura.ToString("dd/MM/yyyy");
        public string TotalFaturaFormatado => TotalFatura.ToString("C2", _cultura);
        public string TotalPagoFormatado => TotalPago.ToString("C2", _cultura);
        public string SaldoFaturaFormatado => SaldoFatura.ToString("C2", _cultura);
        public string SaldoCor => SaldoFatura > 0m ? "#FF5555" : "#00FF66";
    }

    public class ResumoFaturasCartao
    {
        public decimal TotalFaturasEmAberto { get; set; }
        public decimal TotalFaturasAtrasadas { get; set; }
        public decimal TotalPagoPeriodo { get; set; }
        public int QuantidadeFaturas { get; set; }
        public List<FaturaCartaoGridItem> Registros { get; set; } = new();
    }

    public class ParametrosPagamentoFatura
    {
        public string FaturaUuid { get; set; } = string.Empty;
        public string UsuarioUuid { get; set; } = string.Empty;
        public string? ContaCorrenteUuid { get; set; }
        public DateTime DataPagamento { get; set; } = DateTime.Today;
        public ModoPagamentoFatura Modo { get; set; } = ModoPagamentoFatura.Total;

        /// <summary>Valor efetivamente pago agora na conta corrente (0 no Parcelamento Total).</summary>
        public decimal ValorPagoAgora { get; set; }

        /// <summary>Saldo restante considerado após o pagamento (editável pelo usuário).</summary>
        public decimal SaldoRestanteInformado { get; set; }

        /// <summary>Valor total final a ser rolado para a próxima fatura (já com juros, editável pelo usuário).</summary>
        public decimal ValorTotalRolarProximoMes { get; set; }

        /// <summary>Quantidade de parcelas (quando ParcelamentoTotal ou ParcialParcelarSaldo).</summary>
        public int QuantidadeParcelas { get; set; } = 2;

        /// <summary>Valor de cada parcela a ser acumulada nas próximas faturas (editável pelo usuário).</summary>
        public decimal ValorCadaParcela { get; set; }

        public string? Observacao { get; set; }
    }

    public static class CartaoCreditoFaturaService
    {
        private const string DescricaoCategoriaPagamentoFatura = "Pagamento Fatura Cartao";

        /// <summary>
        /// Lista as faturas aplicando a regra de identificação da fatura ATUAL, ATRASADA e FUTURA por cartão.
        /// O botão PAGAR só fica habilitado para fatura ATUAL ou ATRASADA com saldo > 0 (mesmo se ainda ABERTA).
        /// </summary>
        public static ResumoFaturasCartao ListarFaturas(
            string? cartaoUuid = null,
            string filtroModo = "ATUAIS_ATRASADAS")
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            CartaoCreditoMovimentoService.AtualizarStatusFaturasFechadas(db, cartaoUuid);

            DateTime hoje = DateTime.Today;

            var cartoesQuery = db.CartoesCredito
                .AsNoTracking()
                .Include(c => c.Bandeira)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(cartaoUuid))
            {
                cartoesQuery = cartoesQuery.Where(c => c.CartaoUuid == cartaoUuid);
            }

            var cartoesMap = cartoesQuery.ToList().ToDictionary(c => c.CartaoUuid);

            var faturasQuery = db.FaturasCartao
                .AsNoTracking()
                .Include(f => f.Lancamentos)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(cartaoUuid))
            {
                faturasQuery = faturasQuery.Where(f => f.CartaoUuid == cartaoUuid);
            }

            var todasFaturas = faturasQuery
                .OrderBy(f => f.VencimentoFatura)
                .ThenBy(f => f.MesAnoFatura)
                .ToList();

            // Calcula para cada cartão qual é o MesAno da sua fatura ATUAL (ciclo corrente)
            var mesAnoAtualPorCartao = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in cartoesMap)
            {
                var cartao = kv.Value;
                var faturasDoCartao = todasFaturas
                    .Where(f => f.CartaoUuid == cartao.CartaoUuid)
                    .OrderBy(f => f.MesAnoFatura)
                    .ToList();

                string mesAnoCicloHoje = CalcularMesAnoCicloAtual(cartao, hoje);

                // A fatura atual é a fatura do ciclo de hoje; se ela já foi paga, ou não existe,
                // considera a primeira fatura em aberto não vencida mais próxima.
                var faturaCiclo = faturasDoCartao.FirstOrDefault(f => f.MesAnoFatura == mesAnoCicloHoje);
                if (faturaCiclo != null && !faturaCiclo.EstaPaga)
                {
                    mesAnoAtualPorCartao[cartao.CartaoUuid] = faturaCiclo.MesAnoFatura;
                }
                else
                {
                    var primeiraNaoVencidaAberta = faturasDoCartao
                        .FirstOrDefault(f => !f.EstaPaga && f.SaldoFatura > 0m && f.VencimentoFatura.Date >= hoje);

                    mesAnoAtualPorCartao[cartao.CartaoUuid] = primeiraNaoVencidaAberta?.MesAnoFatura ?? mesAnoCicloHoje;
                }
            }

            var itens = new List<FaturaCartaoGridItem>();

            foreach (var fat in todasFaturas)
            {
                if (!cartoesMap.TryGetValue(fat.CartaoUuid, out var cartao))
                    continue;

                string mesAnoAtual = mesAnoAtualPorCartao.TryGetValue(fat.CartaoUuid, out var ma)
                    ? ma
                    : CalcularMesAnoCicloAtual(cartao, hoje);

                bool paga = fat.StatusFatura == "PAGA" || (fat.TotalFatura > 0m && fat.SaldoFatura <= 0m);
                bool atrasada = !paga && fat.SaldoFatura > 0m && fat.VencimentoFatura.Date < hoje;
                bool atual = string.Equals(fat.MesAnoFatura, mesAnoAtual, StringComparison.OrdinalIgnoreCase);
                bool futura = !atrasada && !atual && string.CompareOrdinal(fat.MesAnoFatura, mesAnoAtual) > 0;

                // REGRA DE NEGÓCIO:
                // Botão PAGAR só habilita para fatura ATUAL ou ATRASADA (mesmo ABERTA) com saldo > 0.
                bool podePagar = !paga && fat.SaldoFatura > 0m && (atual || atrasada);

                string motivoBloqueio = string.Empty;
                if (paga) motivoBloqueio = "Fatura já quitada.";
                else if (fat.SaldoFatura <= 0m) motivoBloqueio = "Fatura sem saldo a pagar.";
                else if (futura) motivoBloqueio = "Fatura futura. Aguarde o fechamento do ciclo atual para pagar.";

                string situacaoExibicao;
                string situacaoCor;
                if (paga)
                {
                    situacaoExibicao = "PAGA";
                    situacaoCor = "#00FF66";
                }
                else if (atrasada)
                {
                    situacaoExibicao = "ATRASADA";
                    situacaoCor = "#FF5555";
                }
                else if (fat.StatusFatura == "PARCIAL")
                {
                    situacaoExibicao = "PARCIAL";
                    situacaoCor = "#FFCC00";
                }
                else if (fat.StatusFatura == "FECHADA")
                {
                    situacaoExibicao = "FECHADA";
                    situacaoCor = "#FFAA00";
                }
                else
                {
                    situacaoExibicao = "ABERTA";
                    situacaoCor = "#3399FF";
                }

                string classCiclo = atrasada ? "ATRASADA" : (atual ? "ATUAL" : (futura ? "FUTURA" : "ANTERIOR"));
                string classCor = atrasada ? "#FF5555" : (atual ? "#00FF66" : (futura ? "#8899AA" : "#00AA44"));

                itens.Add(new FaturaCartaoGridItem
                {
                    FaturaUuid = fat.FaturaUuid,
                    CartaoUuid = fat.CartaoUuid,
                    NomeCartao = cartao.NomeExibicao,
                    NomeBandeira = cartao.NomeBandeira,
                    CorCartaoHex = cartao.CorHex,
                    MesAnoFatura = fat.MesAnoFatura,
                    CompetenciaFormatada = FormatarCompetenciaMMYYYY(fat.MesAnoFatura),
                    DataFechamento = fat.DataFechamento,
                    VencimentoFatura = fat.VencimentoFatura,
                    TotalFatura = fat.TotalFatura,
                    TotalPago = fat.TotalPago,
                    SaldoFatura = fat.SaldoFatura,
                    QuantidadeLancamentos = fat.Lancamentos?.Count ?? 0,
                    StatusFatura = fat.StatusFatura,
                    SituacaoExibicao = situacaoExibicao,
                    SituacaoCor = situacaoCor,
                    ClassificacaoCiclo = classCiclo,
                    ClassificacaoCor = classCor,
                    EhFaturaAtual = atual,
                    EhFaturaAtrasada = atrasada,
                    EhFaturaFutura = futura,
                    PodePagar = podePagar,
                    MotivoBloqueioPagamento = motivoBloqueio
                });
            }

            // Aplica o filtro selecionado na tela
            IEnumerable<FaturaCartaoGridItem> filtrados = filtroModo switch
            {
                "ATUAIS_ATRASADAS" => itens.Where(i => (i.EhFaturaAtual || i.EhFaturaAtrasada) && i.TotalFatura > 0m),
                "EM_ABERTO" => itens.Where(i => i.SaldoFatura > 0m && i.StatusFatura != "PAGA"),
                "FUTURAS" => itens.Where(i => i.EhFaturaFutura && i.TotalFatura > 0m),
                "PAGAS" => itens.Where(i => i.StatusFatura == "PAGA"),
                _ => itens.Where(i => i.TotalFatura > 0m || i.TotalPago > 0m)
            };

            var listaFinal = filtrados
                .OrderByDescending(i => i.EhFaturaAtrasada)
                .ThenByDescending(i => i.EhFaturaAtual)
                .ThenBy(i => i.VencimentoFatura)
                .ThenBy(i => i.NomeCartao)
                .ToList();

            return new ResumoFaturasCartao
            {
                TotalFaturasEmAberto = itens.Where(i => i.SaldoFatura > 0m && i.StatusFatura != "PAGA").Sum(i => i.SaldoFatura),
                TotalFaturasAtrasadas = itens.Where(i => i.EhFaturaAtrasada).Sum(i => i.SaldoFatura),
                TotalPagoPeriodo = listaFinal.Sum(i => i.TotalPago),
                QuantidadeFaturas = listaFinal.Count,
                Registros = listaFinal
            };
        }

        public static FaturaCartao? ObterFaturaComCartao(string faturaUuid)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            return db.FaturasCartao
                .AsNoTracking()
                .Include(f => f.CartaoCredito)
                    .ThenInclude(c => c!.Bandeira)
                .Include(f => f.CartaoCredito)
                    .ThenInclude(c => c!.ContaCorrente)
                .FirstOrDefault(f => f.FaturaUuid == faturaUuid);
        }

        public static List<LancamentoCartaoGridItem> ListarLancamentosDaFatura(string faturaUuid)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            var lista = db.LancamentosCartao
                .AsNoTracking()
                .Include(l => l.CartaoCredito)
                .Include(l => l.FaturaCartao)
                .Include(l => l.Categoria)
                .Include(l => l.Entidade)
                .Where(l => l.FaturaUuid == faturaUuid)
                .OrderBy(l => l.DataLancamento)
                .ThenBy(l => l.CriadoEm)
                .ToList();

            return lista.Select(l => new LancamentoCartaoGridItem
            {
                LancamentoCartaoUuid = l.LancamentoCartaoUuid,
                GrupoParcelamentoUuid = l.GrupoParcelamentoUuid,
                CartaoUuid = l.CartaoUuid,
                FaturaUuid = l.FaturaUuid,
                DataLancamento = l.DataLancamento,
                NomeCartao = l.CartaoCredito?.NomeExibicao ?? "-",
                CorCartaoHex = l.CartaoCredito?.CorHex ?? "#008552",
                MesAnoFatura = l.FaturaCartao?.MesAnoFatura ?? "-",
                CompetenciaFatura = FormatarCompetenciaMMYYYY(l.FaturaCartao?.MesAnoFatura),
                StatusFatura = l.FaturaCartao?.StatusFatura ?? "ABERTA",
                StatusFaturaCor = l.FaturaCartao?.StatusCor ?? "#3399FF",
                Descricao = l.Descricao,
                NomeCategoria = l.Categoria?.Descricao ?? "-",
                NomeFavorecido = l.Entidade?.NomeRazao ?? "-",
                ParcelaAtual = l.ParcelaAtual,
                NrParcelas = l.NrParcelas,
                ValorParcela = l.ValorParcela,
                Observacao = l.Observacao
            }).ToList();
        }

        /// <summary>
        /// Calcula a sugestão de valor total para rolagem de 1 mês usando juros compostos (fator 1 + i).
        /// </summary>
        public static decimal CalcularSugestaoRolagemProximoMes(decimal saldoRestante, decimal taxaMensalDecimal)
        {
            if (saldoRestante <= 0m) return 0m;
            if (taxaMensalDecimal <= 0m) return Math.Round(saldoRestante, 2, MidpointRounding.AwayFromZero);

            return Math.Round(saldoRestante * (1m + taxaMensalDecimal), 2, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Calcula a sugestão do valor de cada parcela (Tabela Price quando há juros, ou divisão simples se taxa = 0).
        /// </summary>
        public static decimal CalcularSugestaoValorParcela(decimal saldoParcelar, int nrParcelas, decimal taxaMensalDecimal)
        {
            if (saldoParcelar <= 0m || nrParcelas <= 0) return 0m;

            if (taxaMensalDecimal <= 0m)
                return Math.Round(saldoParcelar / nrParcelas, 2, MidpointRounding.AwayFromZero);

            double i = (double)taxaMensalDecimal;
            double fator = Math.Pow(1.0 + i, nrParcelas);
            double parcela = (double)saldoParcelar * (i * fator) / (fator - 1.0);

            return Math.Round((decimal)parcela, 2, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Processa o pagamento (Total, Parcelamento Total ou Parcial com manutenção/rolagem/parcelamento do saldo).
        /// </summary>
        public static void RegistrarPagamentoFatura(ParametrosPagamentoFatura p)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            // 1) Validação prévia e obtenção de metadados fora da transação de escrita
            FaturaCartao? faturaSnapshot;
            CartaoCredito? cartaoSnapshot;
            string categoriaPagamentoUuid;

            using (var dbCheck = new AppDbContext())
            {
                faturaSnapshot = dbCheck.FaturasCartao
                    .AsNoTracking()
                    .Include(f => f.CartaoCredito)
                    .FirstOrDefault(f => f.FaturaUuid == p.FaturaUuid);

                if (faturaSnapshot == null)
                    throw new InvalidOperationException("Fatura não encontrada.");

                if (faturaSnapshot.StatusFatura == "PAGA" || faturaSnapshot.SaldoFatura <= 0m)
                    throw new InvalidOperationException("Esta fatura já está quitada.");

                cartaoSnapshot = faturaSnapshot.CartaoCredito
                    ?? throw new InvalidOperationException("Cartão vinculado à fatura não encontrado.");

                string userIdBase = !string.IsNullOrWhiteSpace(p.UsuarioUuid) ? p.UsuarioUuid : cartaoSnapshot.UsuarioUuid;
                categoriaPagamentoUuid = ObterOuCriarCategoriaPagamentoCartao(dbCheck, userIdBase);
            }

            // Valida valores conforme o modo selecionado
            decimal valorPagoAgora = 0m;
            if (p.Modo == ModoPagamentoFatura.Total)
            {
                valorPagoAgora = p.ValorPagoAgora > 0m ? p.ValorPagoAgora : faturaSnapshot.SaldoFatura;
            }
            else if (p.Modo == ModoPagamentoFatura.ParcelamentoTotal)
            {
                valorPagoAgora = 0m;
                if (p.QuantidadeParcelas < 2 || p.QuantidadeParcelas > 48)
                    throw new InvalidOperationException("Informe entre 2 e 48 parcelas para o parcelamento total.");
                if (p.ValorCadaParcela <= 0m)
                    throw new InvalidOperationException("Informe um valor maior que zero para cada parcela.");
            }
            else
            {
                valorPagoAgora = p.ValorPagoAgora;
                if (valorPagoAgora <= 0m)
                    throw new InvalidOperationException("Informe o valor pago agora maior que zero.");
                if (valorPagoAgora >= faturaSnapshot.SaldoFatura)
                    throw new InvalidOperationException("O valor pago parcial deve ser menor que o saldo da fatura. Para quitar tudo, selecione PAGAMENTO TOTAL.");

                if (p.Modo == ModoPagamentoFatura.ParcialRolarProximoMes && p.ValorTotalRolarProximoMes <= 0m)
                    throw new InvalidOperationException("Informe o valor total a rolar para a próxima fatura.");

                if (p.Modo == ModoPagamentoFatura.ParcialParcelarSaldo)
                {
                    if (p.QuantidadeParcelas < 2 || p.QuantidadeParcelas > 48)
                        throw new InvalidOperationException("Informe entre 2 e 48 parcelas para parcelar o saldo restante.");
                    if (p.ValorCadaParcela <= 0m)
                        throw new InvalidOperationException("Informe um valor maior que zero para cada parcela.");
                }
            }

            // 2) Se há desembolso imediato e conta corrente selecionada, lança primeiro o débito bancário
            //    (feito fora da transação do db de cartões para evitar lock no SQLite).
            string? lancamentoBancarioUuid = null;
            string compFormatada = FormatarCompetenciaMMYYYY(faturaSnapshot.MesAnoFatura);
            string userIdFinal = !string.IsNullOrWhiteSpace(p.UsuarioUuid) ? p.UsuarioUuid : cartaoSnapshot.UsuarioUuid;

            if (valorPagoAgora > 0m && !string.IsNullOrWhiteSpace(p.ContaCorrenteUuid))
            {
                string prefixoDesc = p.Modo == ModoPagamentoFatura.Total
                    ? "PGTO FATURA"
                    : "PGTO PARCIAL FATURA";

                var lancBancario = new LancamentoConta
                {
                    LancamentoUuid = Guid.NewGuid().ToString(),
                    UsuarioUuid = userIdFinal,
                    ContaUuid = p.ContaCorrenteUuid,
                    CategoriaUuid = categoriaPagamentoUuid,
                    DataLancamento = p.DataPagamento.Date,
                    Descricao = $"{prefixoDesc} {cartaoSnapshot.Descricao.ToUpperInvariant()} ({compFormatada})",
                    Tipo = "D",
                    Valor = valorPagoAgora,
                    Observacao = string.IsNullOrWhiteSpace(p.Observacao) ? null : p.Observacao.Trim(),
                    Conciliado = true,
                    DataConciliacao = p.DataPagamento.Date
                };

                MovimentacaoContaService.IncluirLancamento(lancBancario);
                lancamentoBancarioUuid = lancBancario.LancamentoUuid;
            }

            // 3) Atualiza fatura, cria rolagem/parcelas nas próximas faturas e ajusta limite do cartão
            using var db = new AppDbContext();
            using var tx = db.Database.BeginTransaction();

            try
            {
                var fatura = db.FaturasCartao.FirstOrDefault(f => f.FaturaUuid == p.FaturaUuid)
                    ?? throw new InvalidOperationException("Fatura não encontrada.");

                var cartao = db.CartoesCredito.FirstOrDefault(c => c.CartaoUuid == fatura.CartaoUuid)
                    ?? throw new InvalidOperationException("Cartão de crédito não encontrado.");

                DateTime agoraUtc = DateTime.UtcNow;
                decimal saldoOriginalAntes = fatura.SaldoFatura;
                decimal jurosAdicionaisNoLimite = 0m;

                if (p.Modo == ModoPagamentoFatura.Total)
                {
                    fatura.TotalPago += valorPagoAgora;
                    fatura.SaldoFatura = 0.00m;
                    fatura.StatusFatura = "PAGA";
                    fatura.DataPagamento = p.DataPagamento.Date;
                    if (!string.IsNullOrWhiteSpace(lancamentoBancarioUuid))
                        fatura.LancamentoPagamentoUuid = lancamentoBancarioUuid;
                    fatura.UpdatedAt = agoraUtc;

                    // Devolve o valor pago ao limite disponível
                    cartao.LimiteAtual = Math.Min(cartao.LimiteTotal, cartao.LimiteAtual + valorPagoAgora);
                    cartao.UpdatedAt = agoraUtc;
                }
                else if (p.Modo == ModoPagamentoFatura.ParcialManterNaFatura)
                {
                    fatura.TotalPago += valorPagoAgora;
                    fatura.SaldoFatura = Math.Max(0m, fatura.TotalFatura - fatura.TotalPago);
                    fatura.StatusFatura = fatura.SaldoFatura <= 0m ? "PAGA" : "PARCIAL";
                    fatura.DataPagamento = p.DataPagamento.Date;
                    if (!string.IsNullOrWhiteSpace(lancamentoBancarioUuid))
                        fatura.LancamentoPagamentoUuid = lancamentoBancarioUuid;
                    fatura.UpdatedAt = agoraUtc;

                    // Devolve o valor pago agora ao limite disponível
                    cartao.LimiteAtual = Math.Min(cartao.LimiteTotal, cartao.LimiteAtual + valorPagoAgora);
                    cartao.UpdatedAt = agoraUtc;
                }
                else if (p.Modo == ModoPagamentoFatura.ParcialRolarProximoMes)
                {
                    decimal saldoBaseRolado = p.SaldoRestanteInformado > 0m
                        ? p.SaldoRestanteInformado
                        : Math.Max(0m, saldoOriginalAntes - valorPagoAgora);

                    decimal valorTotalRolar = Math.Round(p.ValorTotalRolarProximoMes, 2, MidpointRounding.AwayFromZero);
                    decimal jurosRolagem = Math.Max(0m, valorTotalRolar - saldoBaseRolado);

                    // Encerra a fatura atual (o saldo restante foi transferido para a próxima fatura)
                    fatura.TotalPago += valorPagoAgora;
                    fatura.SaldoFatura = 0.00m;
                    fatura.StatusFatura = "PAGA";
                    fatura.DataPagamento = p.DataPagamento.Date;
                    if (!string.IsNullOrWhiteSpace(lancamentoBancarioUuid))
                        fatura.LancamentoPagamentoUuid = lancamentoBancarioUuid;
                    fatura.UpdatedAt = agoraUtc;

                    // Cria/obtém a próxima fatura e lança o saldo rolado + juros
                    var (anoProx, mesProx, dataFechProx, dataVencProx) = ObterProximoCicloDaFatura(cartao, fatura.MesAnoFatura);
                    string mesAnoProx = $"{anoProx:D4}-{mesProx:D2}";
                    var proximaFatura = ObterOuCriarFatura(db, userIdFinal, cartao, mesAnoProx, dataFechProx, dataVencProx);

                    string obsRolagem = $"Rolagem fatura {compFormatada} | Saldo: {saldoBaseRolado:N2} | Juros: {jurosRolagem:N2}";
                    if (!string.IsNullOrWhiteSpace(p.Observacao))
                        obsRolagem += $" | {p.Observacao.Trim()}";

                    var lancRolagem = new LancamentoCartao
                    {
                        LancamentoCartaoUuid = Guid.NewGuid().ToString(),
                        UsuarioUuid = userIdFinal,
                        CartaoUuid = cartao.CartaoUuid,
                        FaturaUuid = proximaFatura.FaturaUuid,
                        CategoriaUuid = categoriaPagamentoUuid,
                        GrupoParcelamentoUuid = Guid.NewGuid().ToString(),
                        DataLancamento = p.DataPagamento.Date,
                        Descricao = $"SALDO ROLADO + JUROS FATURA {compFormatada}",
                        ValorParcela = valorTotalRolar,
                        NrParcelas = 1,
                        ParcelaAtual = 1,
                        Observacao = obsRolagem,
                        CriadoEm = agoraUtc,
                        UpdatedAt = agoraUtc
                    };

                    db.LancamentosCartao.Add(lancRolagem);
                    proximaFatura.TotalFatura += valorTotalRolar;
                    proximaFatura.SaldoFatura = Math.Max(0m, proximaFatura.TotalFatura - proximaFatura.TotalPago);
                    proximaFatura.UpdatedAt = agoraUtc;

                    // Devolve o valor pago agora e desconta os juros adicionais do limite
                    jurosAdicionaisNoLimite = jurosRolagem;
                    cartao.LimiteAtual = Math.Min(cartao.LimiteTotal, cartao.LimiteAtual + valorPagoAgora - jurosAdicionaisNoLimite);
                    cartao.UpdatedAt = agoraUtc;
                }
                else if (p.Modo == ModoPagamentoFatura.ParcelamentoTotal || p.Modo == ModoPagamentoFatura.ParcialParcelarSaldo)
                {
                    decimal saldoBaseParcelado = p.Modo == ModoPagamentoFatura.ParcelamentoTotal
                        ? (p.SaldoRestanteInformado > 0m ? p.SaldoRestanteInformado : saldoOriginalAntes)
                        : (p.SaldoRestanteInformado > 0m ? p.SaldoRestanteInformado : Math.Max(0m, saldoOriginalAntes - valorPagoAgora));

                    int qtdParcelas = Math.Clamp(p.QuantidadeParcelas, 2, 48);
                    decimal valorParcela = Math.Round(p.ValorCadaParcela, 2, MidpointRounding.AwayFromZero);
                    decimal totalParcelado = valorParcela * qtdParcelas;
                    decimal jurosParcelamento = Math.Max(0m, totalParcelado - saldoBaseParcelado);

                    // Encerra a fatura atual (o saldo restante foi parcelado nas próximas faturas)
                    fatura.TotalPago += valorPagoAgora;
                    fatura.SaldoFatura = 0.00m;
                    fatura.StatusFatura = "PAGA";
                    fatura.DataPagamento = p.DataPagamento.Date;
                    if (!string.IsNullOrWhiteSpace(lancamentoBancarioUuid))
                        fatura.LancamentoPagamentoUuid = lancamentoBancarioUuid;
                    fatura.UpdatedAt = agoraUtc;

                    string grupoUuid = Guid.NewGuid().ToString();
                    string tituloParcela = p.Modo == ModoPagamentoFatura.ParcelamentoTotal
                        ? $"PARCELAMENTO FATURA {compFormatada}"
                        : $"PARCELAMENTO SALDO FATURA {compFormatada}";

                    string obsParc = $"Base parcelada: {saldoBaseParcelado:N2} | {qtdParcelas}x de {valorParcela:N2} | Juros: {jurosParcelamento:N2}";
                    if (!string.IsNullOrWhiteSpace(p.Observacao))
                        obsParc += $" | {p.Observacao.Trim()}";

                    var (anoCiclo, mesCiclo, dataFechCiclo, dataVencCiclo) = ObterProximoCicloDaFatura(cartao, fatura.MesAnoFatura);

                    for (int parcela = 1; parcela <= qtdParcelas; parcela++)
                    {
                        if (parcela > 1)
                        {
                            (anoCiclo, mesCiclo, dataFechCiclo, dataVencCiclo) = AvancarUmCiclo(cartao, anoCiclo, mesCiclo);
                        }

                        string mesAnoDest = $"{anoCiclo:D4}-{mesCiclo:D2}";
                        var fatDestino = ObterOuCriarFatura(db, userIdFinal, cartao, mesAnoDest, dataFechCiclo, dataVencCiclo);

                        var lancParc = new LancamentoCartao
                        {
                            LancamentoCartaoUuid = Guid.NewGuid().ToString(),
                            UsuarioUuid = userIdFinal,
                            CartaoUuid = cartao.CartaoUuid,
                            FaturaUuid = fatDestino.FaturaUuid,
                            CategoriaUuid = categoriaPagamentoUuid,
                            GrupoParcelamentoUuid = grupoUuid,
                            DataLancamento = p.DataPagamento.Date,
                            Descricao = tituloParcela,
                            ValorParcela = valorParcela,
                            NrParcelas = qtdParcelas,
                            ParcelaAtual = parcela,
                            Observacao = obsParc,
                            CriadoEm = agoraUtc,
                            UpdatedAt = agoraUtc
                        };

                        db.LancamentosCartao.Add(lancParc);
                        fatDestino.TotalFatura += valorParcela;
                        fatDestino.SaldoFatura = Math.Max(0m, fatDestino.TotalFatura - fatDestino.TotalPago);
                        fatDestino.UpdatedAt = agoraUtc;
                    }

                    // Devolve o valor pago agora (0 no parcelamento total) e desconta apenas os juros adicionais do limite
                    jurosAdicionaisNoLimite = jurosParcelamento;
                    cartao.LimiteAtual = Math.Min(cartao.LimiteTotal, cartao.LimiteAtual + valorPagoAgora - jurosAdicionaisNoLimite);
                    cartao.UpdatedAt = agoraUtc;
                }

                db.SaveChanges();
                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // =====================================================================
        // HELPERS INTERNOS
        // =====================================================================

        private static string ObterOuCriarCategoriaPagamentoCartao(AppDbContext db, string usuarioUuid)
        {
            var existente = db.Categorias
                .FirstOrDefault(c => c.Tipo == "D" && c.Descricao == DescricaoCategoriaPagamentoFatura);

            if (existente != null)
                return existente.CategoriaUuid;

            var grupoPaiDespesa = db.Categorias
                .AsNoTracking()
                .FirstOrDefault(c => c.Tipo == "D" && c.Nivel == 1);

            DateTime agora = DateTime.UtcNow;
            var nova = new Categoria
            {
                CategoriaUuid = Guid.NewGuid().ToString(),
                UsuarioUuid = usuarioUuid,
                PaiUuid = grupoPaiDespesa?.CategoriaUuid,
                Descricao = DescricaoCategoriaPagamentoFatura,
                Tipo = "D",
                Nivel = grupoPaiDespesa != null ? (short)2 : (short)1,
                AceitaLancamento = true,
                CriadoEm = agora,
                AtualizadoEm = agora
            };

            db.Categorias.Add(nova);
            db.SaveChanges();
            return nova.CategoriaUuid;
        }

        private static FaturaCartao ObterOuCriarFatura(
            AppDbContext db,
            string usuarioUuid,
            CartaoCredito cartao,
            string mesAnoFatura,
            DateTime dataFechamento,
            DateTime dataVencimento)
        {
            var existente = db.FaturasCartao
                .FirstOrDefault(f => f.CartaoUuid == cartao.CartaoUuid && f.MesAnoFatura == mesAnoFatura);

            if (existente != null)
                return existente;

            DateTime agoraUtc = DateTime.UtcNow;
            var nova = new FaturaCartao
            {
                FaturaUuid = Guid.NewGuid().ToString(),
                UsuarioUuid = usuarioUuid,
                CartaoUuid = cartao.CartaoUuid,
                MesAnoFatura = mesAnoFatura,
                DataFechamento = dataFechamento.Date,
                VencimentoFatura = dataVencimento.Date,
                TotalFatura = 0.00m,
                TotalPago = 0.00m,
                SaldoFatura = 0.00m,
                StatusFatura = "ABERTA",
                CriadoEm = agoraUtc,
                UpdatedAt = agoraUtc
            };

            db.FaturasCartao.Add(nova);
            return nova;
        }

        private static string CalcularMesAnoCicloAtual(CartaoCredito cartao, DateTime referencia)
        {
            int anoFech = referencia.Year;
            int mesFech = referencia.Month;

            DateTime fechamentoMes = CriarDataSegura(anoFech, mesFech, cartao.DiaFechamento);

            if (referencia.Date > fechamentoMes.Date)
            {
                DateTime proximo = new DateTime(anoFech, mesFech, 1).AddMonths(1);
                anoFech = proximo.Year;
                mesFech = proximo.Month;
            }

            DateTime baseVencimento = cartao.DiaVencimento <= cartao.DiaFechamento
                ? new DateTime(anoFech, mesFech, 1).AddMonths(1)
                : new DateTime(anoFech, mesFech, 1);

            return $"{baseVencimento.Year:D4}-{baseVencimento.Month:D2}";
        }

        private static (int anoVenc, int mesVenc, DateTime dataFechamento, DateTime dataVencimento) ObterProximoCicloDaFatura(
            CartaoCredito cartao,
            string mesAnoAtual)
        {
            if (DateTime.TryParseExact(mesAnoAtual + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
            {
                return AvancarUmCiclo(cartao, dt.Year, dt.Month);
            }

            DateTime hoje = DateTime.Today;
            return AvancarUmCiclo(cartao, hoje.Year, hoje.Month);
        }

        private static (int anoVenc, int mesVenc, DateTime dataFechamento, DateTime dataVencimento) AvancarUmCiclo(
            CartaoCredito cartao,
            int anoVencAtual,
            int mesVencAtual)
        {
            DateTime proxVencRef = new DateTime(anoVencAtual, mesVencAtual, 1).AddMonths(1);
            DateTime dataVenc = CriarDataSegura(proxVencRef.Year, proxVencRef.Month, cartao.DiaVencimento);

            DateTime fechRef = cartao.DiaVencimento <= cartao.DiaFechamento
                ? proxVencRef.AddMonths(-1)
                : proxVencRef;

            DateTime dataFech = CriarDataSegura(fechRef.Year, fechRef.Month, cartao.DiaFechamento);

            return (proxVencRef.Year, proxVencRef.Month, dataFech, dataVenc);
        }

        private static DateTime CriarDataSegura(int ano, int mes, int diaDesejado)
        {
            int ultimoDia = DateTime.DaysInMonth(ano, mes);
            int dia = Math.Clamp(diaDesejado, 1, ultimoDia);
            return new DateTime(ano, mes, dia);
        }

        public static string FormatarCompetenciaMMYYYY(string? mesAno)
        {
            if (string.IsNullOrWhiteSpace(mesAno))
                return "-";

            if (DateTime.TryParseExact(mesAno + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                return dt.ToString("MM/yyyy", CultureInfo.InvariantCulture);

            return mesAno.Replace('-', '/');
        }
    }
}