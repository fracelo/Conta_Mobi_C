using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ContaMobi.Data;
using ContaMobi.Models;
using ContaMobi.Services;
using ContaMobi.Views;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Windows.Graphics;
using Windows.UI;

namespace ContaMobi
{
    public sealed partial class MainWindow : Window
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private bool _telaInicializada = false;
        private bool _formatandoDataGrafico = false;

        public MainWindow()
        {
            this.InitializeComponent();
            ContaMobi.Helpers.UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(1180, 740));

            if (this.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Maximize();
            }

            this.Closed += (s, e) => Environment.Exit(0);

            MainContentFrame.NavigationFailed += (s, e) =>
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO NAVEGACAO FRAME]: {e.Exception?.Message}");
                if (TxtStatusBanco != null)
                {
                    TxtStatusBanco.Text = $"> [ERRO NAVEGACAO]: {e.Exception?.Message}";
                }
                e.Handled = true;
            };

            TxtDataSistema.Text = $"DATA: {DateTime.Now:dd/MM/yyyy}";

            AtualizarDatasFiltroContasPR();
            AtualizarDatasFiltroGraficos();
            AtualizarDatasFiltroVendas();
            _telaInicializada = true;

            CarregarResumoInicial();

            _ = BancoSyncService.SincronizarBancosSeVazioAsync();
            _ = SincronizarPlanoCabecalhoAsync();
        }

        private async Task SincronizarPlanoCabecalhoAsync()
        {
            try
            {
                var perm = await PlanoUsuarioSyncService.SincronizarPlanosEUsuarioAsync();

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (TxtPlanoUsuario == null)
                        return;

                    string nomeExibir = perm.PlanoNome.ToUpperInvariant();
                    if (perm.PlanoVencido)
                    {
                        TxtPlanoUsuario.Text = $"PLANO: {nomeExibir} [VENCIDO]";
                        TxtPlanoUsuario.Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 85, 85));
                    }
                    else if (string.Equals(perm.PlanoCodigo, "pro", StringComparison.OrdinalIgnoreCase))
                    {
                        TxtPlanoUsuario.Text = $"PLANO: {nomeExibir}";
                        TxtPlanoUsuario.Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 255, 102));
                    }
                    else if (string.Equals(perm.PlanoCodigo, "intermediario", StringComparison.OrdinalIgnoreCase))
                    {
                        TxtPlanoUsuario.Text = $"PLANO: {nomeExibir}";
                        TxtPlanoUsuario.Foreground = new SolidColorBrush(Color.FromArgb(255, 51, 153, 255));
                    }
                    else
                    {
                        TxtPlanoUsuario.Text = $"PLANO: {nomeExibir}";
                        TxtPlanoUsuario.Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 204, 0));
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO SYNC PLANO]: {ex.Message}");
            }
        }

        private void CarregarResumoInicial()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    int totalBancos = db.Bancos.Count();
                    int totalCategorias = db.Categorias.Count();
                    var contas = db.ContasCorrentes.AsNoTracking().ToList();
                    int totalContas = contas.Count;

                    TxtStatusBanco.Text = $"> [OK] SQLite conectado! Bancos: {totalBancos} | Categorias: {totalCategorias} | Contas: {totalContas}";

                    decimal saldoInicialTotal = contas.Sum(c => c.SaldoInicial);
                    DateTime hojeFim = DateTime.Today.AddDays(1).AddTicks(-1);

                    var lancamentosAteHoje = db.Set<LancamentoConta>()
                        .AsNoTracking()
                        .Where(l => l.DataLancamento <= hojeFim)
                        .Select(l => new { l.Tipo, l.Valor })
                        .ToList();

                    decimal totalCreditos = lancamentosAteHoje
                        .Where(l => l.Tipo == "C")
                        .Sum(l => Math.Abs(l.Valor));

                    decimal totalDebitos = lancamentosAteHoje
                        .Where(l => l.Tipo == "D")
                        .Sum(l => Math.Abs(l.Valor));

                    decimal saldoConsolidado = saldoInicialTotal + totalCreditos - totalDebitos;

                    if (TxtSaldoTotal != null)
                    {
                        TxtSaldoTotal.Text = saldoConsolidado.ToString("C2", _cultura);
                        TxtSaldoTotal.Foreground = saldoConsolidado >= 0m
                            ? new SolidColorBrush(Color.FromArgb(255, 0, 255, 102))
                            : new SolidColorBrush(Color.FromArgb(255, 255, 85, 85));
                    }

                    int anoAtual = DateTime.Today.Year;
                    int mesAtual = DateTime.Today.Month;

                    var (creditos, debitos) = OrcamentoService.ObterItensEdicaoMes(anoAtual, mesAtual);

                    decimal totalPlanCred = creditos.Sum(c => c.ValorPlanejado);
                    decimal totalRealCred = creditos.Sum(c => c.ValorRealizado);
                    decimal totalPlanDeb = debitos.Sum(d => d.ValorPlanejado);
                    decimal totalRealDeb = debitos.Sum(d => d.ValorRealizado);

                    decimal saldoPlanMes = totalPlanCred - totalPlanDeb;
                    decimal saldoRealMes = totalRealCred - totalRealDeb;

                    if (TxtOrcamentoMesResumo != null)
                    {
                        TxtOrcamentoMesResumo.Text =
                            $"Plan: {saldoPlanMes.ToString("C2", _cultura)}\n" +
                            $"Real: {saldoRealMes.ToString("C2", _cultura)}";
                    }
                }
            }
            catch (Exception ex)
            {
                TxtStatusBanco.Text = $"> [ALERTA] Erro ao ler banco local: {ex.Message}";
                if (TxtSaldoTotal != null) TxtSaldoTotal.Text = "R$ 0,00";
                if (TxtOrcamentoMesResumo != null)
                {
                    TxtOrcamentoMesResumo.Text = "Plan: R$ 0,00\nReal: R$ 0,00";
                }
            }

            CarregarGraficoSaldoContas();
            CarregarGraficoFaturasCartoes();
            CarregarGraficosContasPR();
            CarregarGraficosMovimentacao();
            CarregarGraficosOrcamentoAno();
            CarregarBlocoAnaliseVendas();
        }

        #region Bloco 1: Saldo por Conta Corrente e Faturas de Cartões

        private void CarregarGraficoSaldoContas()
        {
            if (GraficoSaldoContas == null)
                return;

            try
            {
                var saldosContas = DashboardGraficosService.ObterSaldoPorContaCorrente();

                GraficoSaldoContas.ConfigurarHierarquico(
                    "SALDO POR CONTA CORRENTE",
                    Color.FromArgb(255, 0, 255, 102),
                    saldosContas);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GRAFICO SALDO CONTAS]: {ex.Message}");
            }
        }

        private void CarregarGraficoFaturasCartoes()
        {
            if (GraficoFaturasCartoes == null)
                return;

            try
            {
                var faturasCartoes = DashboardGraficosService.ObterFaturasAbertasPorCartao();

                GraficoFaturasCartoes.ConfigurarHierarquico(
                    "FATURAS EM ABERTO POR CARTÃO",
                    Color.FromArgb(255, 255, 170, 0),
                    faturasCartoes);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GRAFICO FATURAS CARTOES]: {ex.Message}");
            }
        }

        #endregion

        #region Bloco 2: Contas a Receber e a Pagar em Aberto (Hierárquico)

        private void AtualizarDatasFiltroContasPR()
        {
            if (CboPeriodoContasPR == null || TxtDataIniContasPR == null || TxtDataFimContasPR == null)
                return;

            string tag = (CboPeriodoContasPR.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "TODOS";
            DateTime hoje = DateTime.Today;

            _formatandoDataGrafico = true;

            if (tag == "TODOS")
            {
                TxtDataIniContasPR.IsEnabled = false;
                TxtDataFimContasPR.IsEnabled = false;
                TxtDataIniContasPR.Text = string.Empty;
                TxtDataFimContasPR.Text = string.Empty;
            }
            else if (tag == "MES_ATUAL")
            {
                DateTime ini = new DateTime(hoje.Year, hoje.Month, 1);
                DateTime fim = ini.AddMonths(1).AddDays(-1);
                TxtDataIniContasPR.IsEnabled = false;
                TxtDataFimContasPR.IsEnabled = false;
                TxtDataIniContasPR.Text = ini.ToString("dd/MM/yyyy");
                TxtDataFimContasPR.Text = fim.ToString("dd/MM/yyyy");
            }
            else if (tag == "PROX_30")
            {
                TxtDataIniContasPR.IsEnabled = false;
                TxtDataFimContasPR.IsEnabled = false;
                TxtDataIniContasPR.Text = hoje.ToString("dd/MM/yyyy");
                TxtDataFimContasPR.Text = hoje.AddDays(30).ToString("dd/MM/yyyy");
            }
            else if (tag == "VENCIDOS")
            {
                TxtDataIniContasPR.IsEnabled = false;
                TxtDataFimContasPR.IsEnabled = false;
                TxtDataIniContasPR.Text = string.Empty;
                TxtDataFimContasPR.Text = hoje.AddDays(-1).ToString("dd/MM/yyyy");
            }
            else
            {
                TxtDataIniContasPR.IsEnabled = true;
                TxtDataFimContasPR.IsEnabled = true;
                if (string.IsNullOrWhiteSpace(TxtDataIniContasPR.Text))
                    TxtDataIniContasPR.Text = new DateTime(hoje.Year, hoje.Month, 1).ToString("dd/MM/yyyy");
                if (string.IsNullOrWhiteSpace(TxtDataFimContasPR.Text))
                    TxtDataFimContasPR.Text = new DateTime(hoje.Year, hoje.Month, 1).AddMonths(1).AddDays(-1).ToString("dd/MM/yyyy");
            }

            _formatandoDataGrafico = false;
        }

        private void CarregarGraficosContasPR()
        {
            if (GraficoContasReceber == null || GraficoContasPagar == null)
                return;

            try
            {
                string tag = (CboPeriodoContasPR.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "TODOS";
                DateTime? dtIni = null;
                DateTime? dtFim = null;

                if (tag == "MES_ATUAL" || tag == "PROX_30" || tag == "PERSONALIZADO")
                {
                    if (DateTime.TryParseExact(TxtDataIniContasPR.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime parsedIni))
                        dtIni = parsedIni;

                    if (DateTime.TryParseExact(TxtDataFimContasPR.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime parsedFim))
                        dtFim = parsedFim;

                    if (dtIni.HasValue && dtFim.HasValue && dtFim.Value < dtIni.Value)
                        dtFim = dtIni;
                }
                else if (tag == "VENCIDOS")
                {
                    dtFim = DateTime.Today.AddDays(-1);
                }

                TxtPeriodoContasPRInfo.Text = tag switch
                {
                    "MES_ATUAL" => $"Títulos em aberto de {TxtDataIniContasPR.Text} até {TxtDataFimContasPR.Text} (clique na fatia pai para ver os filhos)",
                    "PROX_30" => $"Títulos em aberto nos próximos 30 dias ({TxtDataIniContasPR.Text} a {TxtDataFimContasPR.Text})",
                    "VENCIDOS" => $"Títulos vencidos até {TxtDataFimContasPR.Text} ainda em aberto",
                    "PERSONALIZADO" => $"Títulos em aberto de {TxtDataIniContasPR.Text} até {TxtDataFimContasPR.Text}",
                    _ => "Todos os títulos em aberto (clique na fatia pai para ver os filhos)"
                };

                var contasReceber = DashboardGraficosService.ObterContasPRPorCategoria("R", dtIni, dtFim);
                var contasPagar = DashboardGraficosService.ObterContasPRPorCategoria("P", dtIni, dtFim);

                GraficoContasReceber.ConfigurarHierarquico(
                    "CONTAS A RECEBER (EM ABERTO)",
                    Color.FromArgb(255, 51, 153, 255),
                    contasReceber);

                GraficoContasPagar.ConfigurarHierarquico(
                    "CONTAS A PAGAR (EM ABERTO)",
                    Color.FromArgb(255, 255, 85, 85),
                    contasPagar);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GRAFICO CONTAS PR]: {ex.Message}");
            }
        }

        private void CboPeriodoContasPR_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_telaInicializada) return;

            AtualizarDatasFiltroContasPR();

            string tag = (CboPeriodoContasPR.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "TODOS";
            if (tag != "PERSONALIZADO")
            {
                CarregarGraficosContasPR();
            }
        }

        private void BtnFiltrarContasPR_Click(object sender, RoutedEventArgs e)
        {
            CarregarGraficosContasPR();
        }

        #endregion

        #region Bloco 3: Movimentações em Conta Corrente (Entradas e Saídas)

        private void AtualizarDatasFiltroGraficos()
        {
            if (CboPeriodoGraficos == null || TxtDataIniGrafico == null || TxtDataFimGrafico == null)
                return;

            string tag = (CboPeriodoGraficos.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "MES_ATUAL";
            DateTime hoje = DateTime.Today;

            _formatandoDataGrafico = true;

            if (tag == "MES_ATUAL")
            {
                DateTime ini = new DateTime(hoje.Year, hoje.Month, 1);
                DateTime fim = ini.AddMonths(1).AddDays(-1);
                TxtDataIniGrafico.IsEnabled = false;
                TxtDataFimGrafico.IsEnabled = false;
                TxtDataIniGrafico.Text = ini.ToString("dd/MM/yyyy");
                TxtDataFimGrafico.Text = fim.ToString("dd/MM/yyyy");
            }
            else if (tag == "MES_PASSADO")
            {
                DateTime mesAnterior = hoje.AddMonths(-1);
                DateTime ini = new DateTime(mesAnterior.Year, mesAnterior.Month, 1);
                DateTime fim = ini.AddMonths(1).AddDays(-1);
                TxtDataIniGrafico.IsEnabled = false;
                TxtDataFimGrafico.IsEnabled = false;
                TxtDataIniGrafico.Text = ini.ToString("dd/MM/yyyy");
                TxtDataFimGrafico.Text = fim.ToString("dd/MM/yyyy");
            }
            else
            {
                TxtDataIniGrafico.IsEnabled = true;
                TxtDataFimGrafico.IsEnabled = true;
                if (string.IsNullOrWhiteSpace(TxtDataIniGrafico.Text))
                    TxtDataIniGrafico.Text = new DateTime(hoje.Year, hoje.Month, 1).ToString("dd/MM/yyyy");
                if (string.IsNullOrWhiteSpace(TxtDataFimGrafico.Text))
                    TxtDataFimGrafico.Text = hoje.ToString("dd/MM/yyyy");
            }

            _formatandoDataGrafico = false;
        }

        private void CarregarGraficosMovimentacao()
        {
            if (GraficoEntradas == null || GraficoSaidas == null)
                return;

            try
            {
                if (!DateTime.TryParseExact(TxtDataIniGrafico.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dtIni))
                    dtIni = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

                if (!DateTime.TryParseExact(TxtDataFimGrafico.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dtFim))
                    dtFim = dtIni.AddMonths(1).AddDays(-1);

                if (dtFim < dtIni)
                    dtFim = dtIni;

                TxtPeriodoGraficoInfo.Text = $"Exibindo lançamentos de {dtIni:dd/MM/yyyy} até {dtFim:dd/MM/yyyy}";

                var entradas = DashboardGraficosService.ObterMovimentacaoPorCategoria("C", dtIni, dtFim);
                var saidas = DashboardGraficosService.ObterMovimentacaoPorCategoria("D", dtIni, dtFim);

                decimal totalReceitasPeriodo = entradas.Sum(e => e.ValorTotal);
                decimal totalDespesasPeriodo = saidas.Sum(s => s.ValorTotal);

                if (TxtReceitasMes != null)
                {
                    TxtReceitasMes.Text = totalReceitasPeriodo.ToString("C2", _cultura);
                    TxtReceitasMes.Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 255, 102));
                }

                if (TxtDespesasMes != null)
                {
                    TxtDespesasMes.Text = totalDespesasPeriodo.ToString("C2", _cultura);
                    TxtDespesasMes.Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 85, 85));
                }

                GraficoEntradas.ConfigurarHierarquico(
                    "ENTRADAS (RECEITAS)",
                    Color.FromArgb(255, 51, 153, 255),
                    entradas);

                GraficoSaidas.ConfigurarHierarquico(
                    "SAÍDAS (DESPESAS)",
                    Color.FromArgb(255, 255, 85, 85),
                    saidas);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GRAFICOS MOVIMENTACAO]: {ex.Message}");
            }
        }

        private void CboPeriodoGraficos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_telaInicializada) return;

            AtualizarDatasFiltroGraficos();

            string tag = (CboPeriodoGraficos.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "MES_ATUAL";
            if (tag != "PERSONALIZADO")
            {
                CarregarGraficosMovimentacao();
            }
        }

        private void BtnFiltrarGraficos_Click(object sender, RoutedEventArgs e)
        {
            CarregarGraficosMovimentacao();
        }

        #endregion

        #region Bloco 4: Orçamento Planejado (Ano Corrente)

        private void CarregarGraficosOrcamentoAno()
        {
            if (GraficoOrcamentoPlanejadoReceitas == null ||
                GraficoOrcamentoPlanejadoDespesas == null)
                return;

            try
            {
                int anoAtual = DateTime.Today.Year;
                TxtTituloOrcamentoPlanejadoAno.Text = $"[ ORÇAMENTO PLANEJADO // ANO {anoAtual} ]";

                var planReceitas = DashboardGraficosService.ObterOrcamentoPlanejadoAnoCorrente("C");
                var planDespesas = DashboardGraficosService.ObterOrcamentoPlanejadoAnoCorrente("D");

                GraficoOrcamentoPlanejadoReceitas.ConfigurarHierarquico(
                    $"RECEITAS PLANEJADAS ({anoAtual})",
                    Color.FromArgb(255, 51, 153, 255),
                    planReceitas);

                GraficoOrcamentoPlanejadoDespesas.ConfigurarHierarquico(
                    $"DESPESAS PLANEJADAS ({anoAtual})",
                    Color.FromArgb(255, 255, 85, 85),
                    planDespesas);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GRAFICOS ORCAMENTO]: {ex.Message}");
            }
        }

        #endregion

        #region Bloco 5: Análise de Pedidos, Custos e Resultado do Período

        private void AtualizarDatasFiltroVendas()
        {
            if (CboPeriodoVendas == null || TxtDataIniVendas == null || TxtDataFimVendas == null)
                return;

            string tag = (CboPeriodoVendas.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "MES_ATUAL";
            DateTime hoje = DateTime.Today;

            _formatandoDataGrafico = true;

            if (tag == "MES_ATUAL")
            {
                DateTime ini = new DateTime(hoje.Year, hoje.Month, 1);
                DateTime fim = ini.AddMonths(1).AddDays(-1);
                TxtDataIniVendas.IsEnabled = false;
                TxtDataFimVendas.IsEnabled = false;
                TxtDataIniVendas.Text = ini.ToString("dd/MM/yyyy");
                TxtDataFimVendas.Text = fim.ToString("dd/MM/yyyy");
            }
            else if (tag == "MES_PASSADO")
            {
                DateTime mesAnterior = hoje.AddMonths(-1);
                DateTime ini = new DateTime(mesAnterior.Year, mesAnterior.Month, 1);
                DateTime fim = ini.AddMonths(1).AddDays(-1);
                TxtDataIniVendas.IsEnabled = false;
                TxtDataFimVendas.IsEnabled = false;
                TxtDataIniVendas.Text = ini.ToString("dd/MM/yyyy");
                TxtDataFimVendas.Text = fim.ToString("dd/MM/yyyy");
            }
            else
            {
                TxtDataIniVendas.IsEnabled = true;
                TxtDataFimVendas.IsEnabled = true;
                if (string.IsNullOrWhiteSpace(TxtDataIniVendas.Text))
                    TxtDataIniVendas.Text = new DateTime(hoje.Year, hoje.Month, 1).ToString("dd/MM/yyyy");
                if (string.IsNullOrWhiteSpace(TxtDataFimVendas.Text))
                    TxtDataFimVendas.Text = hoje.ToString("dd/MM/yyyy");
            }

            _formatandoDataGrafico = false;
        }

        private void CarregarBlocoAnaliseVendas()
        {
            if (TxtDataIniVendas == null || TxtDataFimVendas == null)
                return;

            try
            {
                DateTime hoje = DateTime.Today;
                DateTime inicioMes = new DateTime(hoje.Year, hoje.Month, 1);
                DateTime fimMes = inicioMes.AddMonths(1).AddDays(-1);

                if (!DateTime.TryParseExact(TxtDataIniVendas.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dtIni))
                    dtIni = inicioMes;

                if (!DateTime.TryParseExact(TxtDataFimVendas.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dtFim))
                    dtFim = fimMes;

                if (dtFim < dtIni)
                    dtFim = dtIni;

                var resumo = DashboardVendasService.ObterAnalisePeriodo(dtIni, dtFim);

                TxtDashVendasSubtitulo.Text =
                    $"Período: {resumo.DataInicio:dd/MM/yyyy} até {resumo.DataFim:dd/MM/yyyy}  |  " +
                    $"Pedidos: {resumo.QuantidadePedidos}  |  Unidades vendidas: {resumo.TotalItensVendidos:N0}";

                TxtDashVendaBruta.Text = resumo.TotalVendaBruta.ToString("C2", _cultura);
                TxtDashQtdPedidos.Text = $"{resumo.QuantidadePedidos} pedido(s)";
                TxtDashTotalDescontos.Text = resumo.TotalDescontos.ToString("C2", _cultura);
                TxtDashLiquidoVendas.Text = resumo.TotalLiquidoVendas.ToString("C2", _cultura);
                TxtDashLiquidoDetalhe.Text =
                    $"Recebido: {resumo.TotalLiquidoJaRecebido.ToString("C2", _cultura)} | " +
                    $"Aberto: {resumo.TotalLiquidoAReceber.ToString("C2", _cultura)}";

                TxtDashDespesaAds.Text = resumo.TotalDespesaAds.ToString("C2", _cultura);
                TxtDashDespesaAdsDetalhe.Text = resumo.QuantidadeLancamentosAds > 0
                    ? $"EMPRESA -> Recarga ADS ({resumo.QuantidadeLancamentosAds} lanç.)"
                    : "EMPRESA -> Recarga ADS";

                TxtDashCustoProdutos.Text = resumo.TotalCustoProdutos.ToString("C2", _cultura);

                if (resumo.ProdutosSemCustoCadastrado > 0)
                {
                    TxtDashAvisoSemCusto.Text = $"[!] {resumo.ProdutosSemCustoCadastrado} item(ns) sem Vlr. Compra";
                    TxtDashAvisoSemCusto.Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 170, 0));
                }
                else
                {
                    TxtDashAvisoSemCusto.Text = "Baseado no Vlr. Compra";
                    TxtDashAvisoSemCusto.Foreground = new SolidColorBrush(Color.FromArgb(255, 136, 204, 153));
                }

                TxtDashResultadoVendas.Text = resumo.ResultadoVendas.ToString("C2", _cultura);
                TxtDashMargemVendas.Text = $"Margem sobre líquido: {resumo.MargemPercentual:N1}%";

                var corResultado = resumo.ResultadoVendas >= 0m
                    ? Color.FromArgb(255, 0, 255, 102)
                    : Color.FromArgb(255, 255, 85, 85);

                var brushResultado = new SolidColorBrush(corResultado);
                TxtDashResultadoVendas.Foreground = brushResultado;
                BorderDashResultado.BorderBrush = brushResultado;

                ListaDashItensMaisVendidos.ItemsSource = resumo.ItensMaisVendidos;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO BLOCO ANALISE VENDAS]: {ex.Message}");
            }
        }

        private void CboPeriodoVendas_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_telaInicializada) return;

            AtualizarDatasFiltroVendas();

            string tag = (CboPeriodoVendas.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "MES_ATUAL";
            if (tag != "PERSONALIZADO")
            {
                CarregarBlocoAnaliseVendas();
            }
        }

        private void BtnFiltrarVendas_Click(object sender, RoutedEventArgs e)
        {
            CarregarBlocoAnaliseVendas();
        }

        #endregion

        private void TxtDataGrafico_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoDataGrafico || sender is not TextBox tb) return;

            _formatandoDataGrafico = true;
            string digitos = new string(tb.Text.Where(char.IsDigit).ToArray());
            if (digitos.Length > 8) digitos = digitos.Substring(0, 8);

            string formatada = digitos.Length switch
            {
                <= 2 => digitos,
                <= 4 => $"{digitos[..2]}/{digitos[2..]}",
                _ => $"{digitos[..2]}/{digitos[2..4]}/{digitos[4..]}"
            };

            if (tb.Text != formatada)
            {
                tb.Text = formatada;
                tb.SelectionStart = formatada.Length;
            }
            _formatandoDataGrafico = false;
        }

        private void NavegarModuloMenu(Type tipoPagina, object? parametro = null)
        {
            PainelDashboard.Visibility = Visibility.Collapsed;
            MainContentFrame.Visibility = Visibility.Visible;
            MainContentFrame.Navigate(tipoPagina, parametro);
            MainContentFrame.BackStack.Clear();
        }

        private async Task MostrarModuloEmConstrucaoAsync(string nomeModulo)
        {
            var aviso = new ContentDialog
            {
                Title = "MODULO EM DESENVOLVIMENTO",
                Content = $"A tela \"{nomeModulo}\" do módulo de Operações ainda será implementada.",
                CloseButtonText = "OK",
                XamlRoot = this.Content.XamlRoot
            };
            await aviso.ShowAsync();
        }

        private async void MenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string modulo)
            {
                modulo = modulo.Trim().ToUpperInvariant();
                TxtModuloAtual.Text = $"> MODULO: {modulo.Replace('_', ' ')}";

                if (modulo == "HOME" || modulo == "INICIO")
                {
                    MainContentFrame.Content = null;
                    MainContentFrame.BackStack.Clear();
                    MainContentFrame.Visibility = Visibility.Collapsed;
                    PainelDashboard.Visibility = Visibility.Visible;
                    CarregarResumoInicial();
                }
                else if (modulo == "CAD_BANCOS" || modulo == "BANCOS")
                {
                    NavegarModuloMenu(typeof(BancosPage));
                }
                else if (modulo == "CAD_CONTAS" || modulo == "CONTAS" || modulo == "CONTAS_CORRENTES" || modulo == "CONTASCORRENTES")
                {
                    NavegarModuloMenu(typeof(ContasCorrentesPage));
                }
                else if (modulo == "CAD_CATEGORIAS" || modulo == "CATEGORIAS")
                {
                    NavegarModuloMenu(typeof(CategoriasPage));
                }
                else if (modulo == "CAD_ENTIDADES" || modulo == "ENTIDADES" || modulo == "FAVORECIDOS")
                {
                    NavegarModuloMenu(typeof(EntidadesPage));
                }
                else if (modulo == "CAD_BANDEIRAS" || modulo == "BANDEIRAS")
                {
                    NavegarModuloMenu(typeof(BandeirasPage));
                }
                else if (modulo == "CAD_CARTOES" || modulo == "CARTOES" || modulo == "CARTOES_CREDITO")
                {
                    TxtModuloAtual.Text = "> MODULO: CADASTRO DE CARTOES DE CREDITO";
                    NavegarModuloMenu(typeof(CartoesCreditoPage));
                }
                else if (modulo == "MOV_LANCAMENTOS" || modulo == "LANCAMENTOS")
                {
                    NavegarModuloMenu(typeof(LancamentosPage));
                }
                else if (modulo == "MOV_LANCAMENTOS_CARTAO" || modulo == "LANCAMENTOS_CARTAO")
                {
                    TxtModuloAtual.Text = "> MODULO: LANCAMENTOS EM CARTOES DE CREDITO";
                    NavegarModuloMenu(typeof(LancamentosCartaoPage));
                }
                else if (modulo == "MOV_FATURAS_CARTAO" || modulo == "FATURAS_CARTAO")
                {
                    TxtModuloAtual.Text = "> MODULO: FATURAS DE CARTOES DE CREDITO";
                    NavegarModuloMenu(typeof(FaturasCartaoPage));
                }
                else if (modulo == "MOV_PAGAR" || modulo == "PAGAR")
                {
                    NavegarModuloMenu(typeof(ContasPRPage), "P");
                }
                else if (modulo == "MOV_RECEBER" || modulo == "RECEBER")
                {
                    NavegarModuloMenu(typeof(ContasPRPage), "R");
                }
                else if (modulo == "ORCAMENTO" || modulo == "ORCAMENTOS")
                {
                    NavegarModuloMenu(typeof(OrcamentosPage));
                }
                else if (modulo == "FLUXO_CAIXA" || modulo == "FLUXOCAIXA")
                {
                    TxtModuloAtual.Text = "> MODULO: FLUXO DE CAIXA PROJETADO";
                    NavegarModuloMenu(typeof(FluxoCaixaPage));
                }
                else if (modulo == "OP_PRODUTOS" || modulo == "PRODUTOS")
                {
                    TxtModuloAtual.Text = "> MODULO: OPERACOES / PRODUTOS";
                    NavegarModuloMenu(typeof(ProdutosPage));
                }
                else if (modulo == "OP_CATEGORIAS_PRODUTOS")
                {
                    TxtModuloAtual.Text = "> MODULO: OPERACOES / CATEGORIAS DE PRODUTOS";
                    NavegarModuloMenu(typeof(CategoriasProdutosPage));
                }
                else if (modulo == "OP_ESTOQUE")
                {
                    TxtModuloAtual.Text = "> MODULO: OPERACOES / ESTOQUE";
                    await MostrarModuloEmConstrucaoAsync("Estoque");
                }
                else if (modulo == "OP_PEDIDOS_COMPRA")
                {
                    TxtModuloAtual.Text = "> MODULO: OPERACOES / PEDIDOS DE COMPRA";
                    await MostrarModuloEmConstrucaoAsync("Pedidos de Compra");
                }
                else if (modulo == "OP_PEDIDOS_VENDA")
                {
                    TxtModuloAtual.Text = "> MODULO: OPERACOES / PEDIDOS DE VENDA";
                    NavegarModuloMenu(typeof(PedidosVendaPage));
                }
                else if (modulo == "OP_FRENTE_CAIXA")
                {
                    TxtModuloAtual.Text = "> MODULO: OPERACOES / FRENTE DE CAIXA";
                    await MostrarModuloEmConstrucaoAsync("Frente de Caixa");
                }
                else if (modulo == "SOBRE")
                {
                    TxtModuloAtual.Text = "> MODULO: SOBRE O SISTEMA & ASSINATURA";
                    NavegarModuloMenu(typeof(SobrePage));
                }
                else
                {
                    PainelDashboard.Visibility = Visibility.Collapsed;
                    MainContentFrame.Visibility = Visibility.Visible;
                }
            }
        }

        private void BtnSair_Click(object sender, RoutedEventArgs e)
        {
            Environment.Exit(0);
        }
    }
}