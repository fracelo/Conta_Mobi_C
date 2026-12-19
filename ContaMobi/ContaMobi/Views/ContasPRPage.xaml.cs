using ContaMobi.Data;
using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using WinRT.Interop;

namespace ContaMobi.Views
{
    public sealed partial class ContasPRPage : Page
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private string _tipoModulo = "P"; // "P" = Pagar | "R" = Receber
        private bool _formatandoData = false;

        // Ordenação padrão: Data de Vencimento crescente
        private bool _ordenarPorCadastro = false; // false = Vencimento (padrão) | true = Data Lançamento
        private bool _ordenacaoAscendente = true; // true = ▲ | false = ▼
        private List<ContaPR> _registrosAtualizados = new();

        private static readonly SolidColorBrush _corAtiva = new(Color.FromArgb(255, 0, 255, 102));      // #00FF66
        private static readonly SolidColorBrush _corInativa = new(Color.FromArgb(255, 0, 85, 34));      // #005522
        private static readonly SolidColorBrush _corHeaderInativo = new(Color.FromArgb(255, 0, 170, 68)); // #00AA44

        // Controle do Easter Egg (importação Shopee XLSX)
        private int _cliquesEasterEgg = 0;
        private DateTime _ultimoCliqueEasterEgg = DateTime.MinValue;

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        public ContasPRPage() : this("P")
        {
        }

        public ContasPRPage(string tipoModulo)
        {
            this.InitializeComponent();
            DefinirTipoModulo(tipoModulo);

            TxtDataInicio.TextChanged += TxtData_TextChanged;
            TxtDataFim.TextChanged += TxtData_TextChanged;

            this.Loaded += (s, e) =>
            {
                ContasPRBaixaService.GarantirColunasBaixa();
                AplicarTitulosModulo();
                CarregarComboContas();
                AtualizarDatasPorPeriodo();
                AtualizarVisualOrdenacao();
                CarregarTitulos();
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is string parametroTipo && !string.IsNullOrWhiteSpace(parametroTipo))
            {
                DefinirTipoModulo(parametroTipo);
                if (this.IsLoaded)
                {
                    AplicarTitulosModulo();
                    CarregarTitulos();
                }
            }
        }

        private void DefinirTipoModulo(string tipo)
        {
            string t = (tipo ?? "P").Trim().ToUpperInvariant();
            _tipoModulo = (t == "R" || t.Contains("RECEBER")) ? "R" : "P";
        }

        private void AplicarTitulosModulo()
        {
            if (TxtTituloPagina == null) return;

            if (_tipoModulo == "R")
            {
                TxtTituloPagina.Text = "[ CONTAS A RECEBER // GESTAO DE RECEBIVEIS ]";
                TxtSubtituloPagina.Text = "CONTROLE DE VENCIMENTOS, MULTAS, JUROS E BAIXAS DE RECEBIMENTOS";
                BtnIncluir.Content = "[+] INCLUIR A RECEBER (F2)";
            }
            else
            {
                TxtTituloPagina.Text = "[ CONTAS A PAGAR // GESTAO DE PAGAMENTOS ]";
                TxtSubtituloPagina.Text = "CONTROLE DE VENCIMENTOS, MULTAS, JUROS E BAIXAS DE CONTAS A PAGAR";
                BtnIncluir.Content = "[+] INCLUIR A PAGAR (F2)";
            }
        }

        private void CarregarComboContas()
        {
            using var db = new AppDbContext();
            var bancosMap = db.Bancos.AsNoTracking().ToDictionary(b => b.CodigoBanco, b => b);
            var contas = db.ContasCorrentes
                .AsNoTracking()
                .OrderBy(c => c.Descricao)
                .ToList();

            CboFiltroConta.Items.Clear();
            CboFiltroConta.Items.Add(new ComboBoxItem
            {
                Content = "TODAS AS CONTAS",
                Tag = string.Empty,
                IsSelected = true
            });

            foreach (var c in contas)
            {
                if (bancosMap.TryGetValue(c.CodigoBanco, out var b))
                    c.Banco = b;

                CboFiltroConta.Items.Add(new ComboBoxItem
                {
                    Content = $"{c.Descricao} ({c.BancoFormatado})",
                    Tag = c.ContaUuid
                });
            }
        }

        private void AtualizarDatasPorPeriodo()
        {
            if (TxtDataInicio == null || TxtDataFim == null || CboFiltroPeriodo == null)
                return;

            string tagPeriodo = (CboFiltroPeriodo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ATRASADOS_60";
            DateTime hoje = DateTime.Today;

            if (tagPeriodo == "ATRASADOS_60")
            {
                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.PlaceholderText = "Atrasados";
                TxtDataInicio.Text = string.Empty;
                TxtDataFim.Text = hoje.AddDays(60).ToString("dd/MM/yyyy");
            }
            else if (tagPeriodo == "HOJE")
            {
                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.PlaceholderText = "dd/mm/aaaa";
                TxtDataInicio.Text = hoje.ToString("dd/MM/yyyy");
                TxtDataFim.Text = hoje.ToString("dd/MM/yyyy");
            }
            else if (tagPeriodo == "SEMANA")
            {
                int diff = (7 + (hoje.DayOfWeek - DayOfWeek.Sunday)) % 7;
                DateTime inicioSemana = hoje.AddDays(-1 * diff);
                DateTime fimSemana = inicioSemana.AddDays(6);

                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.PlaceholderText = "dd/mm/aaaa";
                TxtDataInicio.Text = inicioSemana.ToString("dd/MM/yyyy");
                TxtDataFim.Text = fimSemana.ToString("dd/MM/yyyy");
            }
            else if (tagPeriodo == "MES")
            {
                DateTime inicioMes = new DateTime(hoje.Year, hoje.Month, 1);
                DateTime fimMes = inicioMes.AddMonths(1).AddDays(-1);

                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.PlaceholderText = "dd/mm/aaaa";
                TxtDataInicio.Text = inicioMes.ToString("dd/MM/yyyy");
                TxtDataFim.Text = fimMes.ToString("dd/MM/yyyy");
            }
            else
            {
                TxtDataInicio.IsEnabled = true;
                TxtDataFim.IsEnabled = true;
                TxtDataInicio.PlaceholderText = "dd/mm/aaaa";
            }
        }

        public void CarregarTitulos()
        {
            if (!this.IsLoaded || ListaContasPR == null)
                return;

            string tagPeriodo = (CboFiltroPeriodo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ATRASADOS_60";
            DateTime hoje = DateTime.Today;

            DateTime dtIni;
            DateTime dtFim;

            if (tagPeriodo == "ATRASADOS_60")
            {
                dtIni = new DateTime(2000, 1, 1);
                if (!DateTime.TryParseExact(TxtDataFim.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out dtFim))
                    dtFim = hoje.AddDays(60);
            }
            else
            {
                if (!DateTime.TryParseExact(TxtDataInicio.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out dtIni))
                    dtIni = new DateTime(hoje.Year, hoje.Month, 1);

                if (!DateTime.TryParseExact(TxtDataFim.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out dtFim))
                    dtFim = dtIni.AddMonths(1).AddDays(-1);
            }

            string? contaUuid = (CboFiltroConta.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            string status = (CboFiltroStatus.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "TODOS";
            string busca = TxtBusca.Text.Trim();

            try
            {
                var resumo = ContasPRService.ListarContas(_tipoModulo, dtIni, dtFim, status, contaUuid, busca);

                IEnumerable<ContaPR> filtrados = resumo.Registros;

                // No modo "Atrasados + 60 dias" com situação "Todos", traz todos os atrasados em aberto
                // + todos os títulos (abertos ou quitados) com vencimento de hoje até +60 dias
                if (tagPeriodo == "ATRASADOS_60" && status == "TODOS")
                {
                    filtrados = filtrados.Where(c => c.DataVencimento.Date >= hoje || !c.EstaQuitado);
                }

                _registrosAtualizados = OrdenarRegistros(filtrados);
                ListaContasPR.ItemsSource = _registrosAtualizados;

                string criterio = _ordenarPorCadastro ? "DATA LANC." : "VENCIMENTO";
                string direcao = _ordenacaoAscendente ? "▲" : "▼";
                TxtTotalRegistros.Text = $"REGISTROS: {_registrosAtualizados.Count} | ORDEM: {criterio} {direcao}";

                decimal totalEmAberto = _registrosAtualizados
                    .Where(c => !c.EstaQuitado)
                    .Sum(c => c.Valor);

                decimal totalQuitado = _registrosAtualizados
                    .Where(c => c.EstaQuitado)
                    .Sum(c => c.ValorPago > 0m ? c.ValorPago : c.Valor);

                string rotuloQuitado = _tipoModulo == "R" ? "Total Recebido" : "Total Pago";
                TxtTotalEmAberto.Text = $"Em Aberto..: {totalEmAberto.ToString("C2", _cultura)}";
                TxtTotalQuitado.Text = $"{rotuloQuitado}..: {totalQuitado.ToString("C2", _cultura)}";
            }
            catch (Exception ex)
            {
                TxtTotalRegistros.Text = $"ERRO: {ex.Message}";
            }
        }

        private List<ContaPR> OrdenarRegistros(IEnumerable<ContaPR> origem)
        {
            if (_ordenarPorCadastro)
            {
                return _ordenacaoAscendente
                    ? origem.OrderBy(c => c.DataLancamento.Date)
                            .ThenBy(c => c.DataVencimento.Date)
                            .ThenBy(c => c.Descricao)
                            .ToList()
                    : origem.OrderByDescending(c => c.DataLancamento.Date)
                            .ThenByDescending(c => c.DataVencimento.Date)
                            .ThenBy(c => c.Descricao)
                            .ToList();
            }

            return _ordenacaoAscendente
                ? origem.OrderBy(c => c.DataVencimento.Date)
                        .ThenBy(c => c.DataLancamento.Date)
                        .ThenBy(c => c.Descricao)
                        .ToList()
                : origem.OrderByDescending(c => c.DataVencimento.Date)
                        .ThenByDescending(c => c.DataLancamento.Date)
                        .ThenBy(c => c.Descricao)
                        .ToList();
        }

        private void DefinirOrdenacao(bool porCadastro, bool ascendente)
        {
            _ordenarPorCadastro = porCadastro;
            _ordenacaoAscendente = ascendente;
            AtualizarVisualOrdenacao();

            _registrosAtualizados = OrdenarRegistros(_registrosAtualizados);
            ListaContasPR.ItemsSource = null;
            ListaContasPR.ItemsSource = _registrosAtualizados;

            string criterio = _ordenarPorCadastro ? "DATA LANC." : "VENCIMENTO";
            string direcao = _ordenacaoAscendente ? "▲" : "▼";
            TxtTotalRegistros.Text = $"REGISTROS: {_registrosAtualizados.Count} | ORDEM: {criterio} {direcao}";
        }

        private void AtualizarVisualOrdenacao()
        {
            if (BtnOrdCadastroAsc == null || BtnOrdVencimentoAsc == null)
                return;

            TxtHeaderCadastro.Foreground = _ordenarPorCadastro ? _corAtiva : _corHeaderInativo;
            TxtHeaderVencimento.Foreground = !_ordenarPorCadastro ? _corAtiva : _corHeaderInativo;

            BtnOrdCadastroAsc.Foreground = (_ordenarPorCadastro && _ordenacaoAscendente) ? _corAtiva : _corInativa;
            BtnOrdCadastroDesc.Foreground = (_ordenarPorCadastro && !_ordenacaoAscendente) ? _corAtiva : _corInativa;
            BtnOrdVencimentoAsc.Foreground = (!_ordenarPorCadastro && _ordenacaoAscendente) ? _corAtiva : _corInativa;
            BtnOrdVencimentoDesc.Foreground = (!_ordenarPorCadastro && !_ordenacaoAscendente) ? _corAtiva : _corInativa;
        }

        private void TxtHeaderCadastro_Tapped(object sender, TappedRoutedEventArgs e)
        {
            bool novaDirecao = _ordenarPorCadastro ? !_ordenacaoAscendente : true;
            DefinirOrdenacao(porCadastro: true, ascendente: novaDirecao);
        }

        private void TxtHeaderVencimento_Tapped(object sender, TappedRoutedEventArgs e)
        {
            bool novaDirecao = !_ordenarPorCadastro ? !_ordenacaoAscendente : true;
            DefinirOrdenacao(porCadastro: false, ascendente: novaDirecao);
        }

        private void BtnOrdCadastroAsc_Click(object sender, RoutedEventArgs e) => DefinirOrdenacao(porCadastro: true, ascendente: true);
        private void BtnOrdCadastroDesc_Click(object sender, RoutedEventArgs e) => DefinirOrdenacao(porCadastro: true, ascendente: false);
        private void BtnOrdVencimentoAsc_Click(object sender, RoutedEventArgs e) => DefinirOrdenacao(porCadastro: false, ascendente: true);
        private void BtnOrdVencimentoDesc_Click(object sender, RoutedEventArgs e) => DefinirOrdenacao(porCadastro: false, ascendente: false);

        private async void BtnRelatorioPdf_Click(object sender, RoutedEventArgs e)
        {
            await GerarRelatorioPdfAsync();
        }

        private async Task GerarRelatorioPdfAsync()
        {
            try
            {
                if (_registrosAtualizados.Count == 0)
                {
                    var vazio = new ContentDialog
                    {
                        Title = "RELATORIO VAZIO",
                        Content = "Não há registros filtrados para gerar o relatório.",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await vazio.ShowAsync();
                    return;
                }

                string contaSelecionada = (CboFiltroConta.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "TODAS AS CONTAS";
                string situacaoSelecionada = (CboFiltroStatus.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Todos";
                string iniTexto = TxtDataInicio.Text.Trim();
                string fimTexto = TxtDataFim.Text.Trim();
                string periodoTexto = string.IsNullOrWhiteSpace(iniTexto)
                    ? $"Atrasados ate {fimTexto}"
                    : $"{iniTexto} a {fimTexto}";

                string caminhoPdf = RelatorioContasPRPdfService.GerarRelatorioAgrupadoPorData(
                    _registrosAtualizados,
                    _tipoModulo,
                    _ordenarPorCadastro,
                    _ordenacaoAscendente,
                    periodoTexto,
                    contaSelecionada,
                    situacaoSelecionada);

                Process.Start(new ProcessStartInfo(caminhoPdf) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "ERRO AO GERAR RELATORIO",
                    Content = ex.Message,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private async void TxtTituloPagina_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (_tipoModulo != "R")
                return;

            DateTime agora = DateTime.UtcNow;
            if ((agora - _ultimoCliqueEasterEgg).TotalSeconds > 2.5)
                _cliquesEasterEgg = 0;

            _ultimoCliqueEasterEgg = agora;
            _cliquesEasterEgg++;

            if (_cliquesEasterEgg >= 5)
            {
                _cliquesEasterEgg = 0;
                await ExecutarImportacaoShopeeAsync();
            }
        }

        private async void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F6)
            {
                e.Handled = true;
                await GerarRelatorioPdfAsync();
                return;
            }

            if (_tipoModulo != "R")
                return;

            bool ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(CoreVirtualKeyStates.Down);
            bool shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                .HasFlag(CoreVirtualKeyStates.Down);

            if (ctrl && shift && e.Key == VirtualKey.S)
            {
                e.Handled = true;
                await ExecutarImportacaoShopeeAsync();
            }
        }

        private async Task ExecutarImportacaoShopeeAsync()
        {
            try
            {
                var escolhaDialog = new ContentDialog
                {
                    Title = "IMPORTACAO SHOPEE (XLSX)",
                    Content = "Escolha qual relatório da Shopee deseja importar:",
                    PrimaryButtonText = "Pedidos (Contas a Receber)",
                    SecondaryButtonText = "Baixas / Créditos (Carteira)",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = this.XamlRoot
                };

                var escolha = await escolhaDialog.ShowAsync();
                if (escolha == ContentDialogResult.None)
                    return;

                var picker = new FileOpenPicker
                {
                    ViewMode = PickerViewMode.List,
                    SuggestedStartLocation = PickerLocationId.Downloads
                };
                picker.FileTypeFilter.Add(".xlsx");

                IntPtr hwnd = GetActiveWindow();
                InitializeWithWindow.Initialize(picker, hwnd);

                var arquivo = await picker.PickSingleFileAsync();
                if (arquivo == null)
                    return;

                if (escolha == ContentDialogResult.Primary)
                {
                    var res = ImportacaoShopeeService.ImportarPlanilhaXlsx(arquivo.Path);
                    CarregarTitulos();

                    var resumoDialog = new ContentDialog
                    {
                        Title = "IMPORTACAO DE PEDIDOS SHOPEE CONCLUIDA",
                        Content = $"Arquivo: {arquivo.Name}\n\n" +
                                  $"• Linhas lidas: {res.TotalLinhasPlanilha}\n" +
                                  $"• Pedidos importados: {res.Importados}\n" +
                                  $"• Total líquido lançado: {res.TotalValorLiquidoImportado.ToString("C2", _cultura)}\n\n" +
                                  $"Ignorados:\n" +
                                  $"• Já existentes no Contas a Receber: {res.IgnoradosJaExistentes}\n" +
                                  $"• Já existentes no Caixa (Lançamentos): {res.IgnoradosJaNoCaixa}\n" +
                                  $"• Cancelados / Não pagos: {res.IgnoradosPorStatus}\n" +
                                  $"• Linhas duplicadas no arquivo: {res.IgnoradosDuplicadosPlanilha}\n" +
                                  $"• Sem data prevista de envio: {res.IgnoradosSemDataEnvio}",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await resumoDialog.ShowAsync();
                }
                else if (escolha == ContentDialogResult.Secondary)
                {
                    var res = ImportacaoBaixaShopeeService.ImportarBaixasXlsx(arquivo.Path);
                    CarregarTitulos();

                    decimal totalCreditado = res.TotalValorBaixado + res.TotalValorLancadoDireto;
                    var resumoDialog = new ContentDialog
                    {
                        Title = "IMPORTACAO DE BAIXAS SHOPEE CONCLUIDA",
                        Content = $"Arquivo: {arquivo.Name}\n\n" +
                                  $"• Transações lidas na tabela: {res.TotalLinhasTabela}\n" +
                                  $"• Baixas efetuadas (Contas a Receber): {res.BaixadosContasReceber} ({res.TotalValorBaixado.ToString("C2", _cultura)})\n" +
                                  $"    - Com acréscimo: {res.BaixadosComAcrescimo} | Com desconto: {res.BaixadosComDesconto}\n" +
                                  $"• Lançados direto na Conta Corrente: {res.LancadosDiretoContaCorrente} ({res.TotalValorLancadoDireto.ToString("C2", _cultura)})\n" +
                                  $"• Total creditado: {totalCreditado.ToString("C2", _cultura)}\n\n" +
                                  $"Ignorados:\n" +
                                  $"• Saídas (não Entrada): {res.IgnoradosNaoEntrada}\n" +
                                  $"• Títulos já baixados: {res.IgnoradosJaBaixados}\n" +
                                  $"• Já lançados no Caixa (Lançamentos): {res.IgnoradosJaLancadosContaCorrente}",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await resumoDialog.ShowAsync();
                }
            }
            catch (Exception ex)
            {
                var erroDialog = new ContentDialog
                {
                    Title = "ERRO NA IMPORTACAO SHOPEE",
                    Content = ex.Message,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erroDialog.ShowAsync();
            }
        }

        private void Filtro_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (this.IsLoaded) CarregarTitulos();
        }

        private void CboFiltroPeriodo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (this.IsLoaded)
            {
                AtualizarDatasPorPeriodo();
                CarregarTitulos();
            }
        }

        private void TxtBusca_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (this.IsLoaded) CarregarTitulos();
        }

        private void BtnFiltrar_Click(object sender, RoutedEventArgs e) => CarregarTitulos();

        private void BtnIncluir_Click(object sender, RoutedEventArgs e)
        {
            string? contaPreSelecionada = (CboFiltroConta.SelectedItem as ComboBoxItem)?.Tag?.ToString();

            var novo = new ContaPR
            {
                ContasPRUuid = Guid.NewGuid().ToString(),
                Tipo = _tipoModulo,
                ContaUuid = string.IsNullOrWhiteSpace(contaPreSelecionada) ? null : contaPreSelecionada,
                DataLancamento = DateTime.Today,
                DataVencimento = DateTime.Today
            };

            AbrirEditor(novo);
        }

        private void BtnEditarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ContaPR conta)
            {
                AbrirEditor(conta);
            }
        }

        private void BtnBaixarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ContaPR conta)
            {
                var modalBaixa = new ContasPRBaixaWindow(conta.ContasPRUuid);
                modalBaixa.Closed += (s, ev) =>
                {
                    if (modalBaixa.BaixaConfirmada)
                    {
                        CarregarTitulos();
                    }
                };
                UIThemeHelper.AbrirModal(modalBaixa);
            }
        }

        private async void BtnEstornarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not ContaPR conta)
                return;

            await ConfirmarEEstornarBaixaAsync(conta);
        }

        private async Task ConfirmarEEstornarBaixaAsync(ContaPR conta)
        {
            try
            {
                var contaSobra = ContasPRBaixaService.ObterContaSobraVinculada(conta.ContasPRUuid);
                string estadoDestino = conta.Tipo == "R" ? "A Receber (Em Aberto)" : "A Pagar (Em Aberto)";

                if (contaSobra != null && contaSobra.EstaQuitado)
                {
                    var avisoBloqueio = new ContentDialog
                    {
                        Title = "ESTORNO BLOQUEADO",
                        Content = $"A conta da diferença gerada por esta baixa (\"{contaSobra.Descricao}\" - {contaSobra.ValorFormatado}) já foi baixada.\n\n" +
                                  "Estorne primeiro a conta da diferença para depois estornar este título.",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await avisoBloqueio.ShowAsync();
                    return;
                }

                string avisoSobra = contaSobra != null
                    ? $"\n• A conta da diferença gerada (\"{contaSobra.Descricao}\" - {contaSobra.ValorFormatado}, Venc. {contaSobra.DataVencimentoFormatada}) será EXCLUÍDA."
                    : string.Empty;

                var dialog = new ContentDialog
                {
                    Title = "CONFIRMAR ESTORNO DE BAIXA",
                    Content = $"Deseja estornar a baixa do título \"{conta.Descricao}\" (Parc. {conta.ParcelaFormatada} - Valor pago: {conta.ValorPagoFormatado})?\n\n" +
                              "Ações que serão executadas:\n" +
                              $"• O título voltará para o estado {estadoDestino} (encargos e data de pagamento zerados).\n" +
                              "• O lançamento correspondente na Conta Corrente será EXCLUÍDO e o saldo recalculado." +
                              avisoSobra,
                    PrimaryButtonText = "Sim, estornar baixa",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                var confirmacao = await dialog.ShowAsync();
                if (confirmacao != ContentDialogResult.Primary)
                    return;

                var resultado = ContasPRBaixaService.EstornarBaixa(conta.ContasPRUuid);
                CarregarTitulos();

                string msgExtra = resultado.ContaSobraExcluida
                    ? " | CONTA DA DIFERENCA EXCLUIDA"
                    : string.Empty;

                TxtTotalRegistros.Text = $"ESTORNO CONCLUIDO{msgExtra} | {TxtTotalRegistros.Text}";
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "ERRO AO ESTORNAR BAIXA",
                    Content = ex.Message,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private async void BtnExcluirLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ContaPR conta)
            {
                await ConfirmarEExcluirContaPRAsync(conta);
            }
        }

        private void ListaContasPR_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (ListaContasPR.SelectedItem is ContaPR selecionado)
            {
                AbrirEditor(selecionado);
            }
        }

        private async void ListaContasPR_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                BtnIncluir_Click(sender, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Enter && ListaContasPR.SelectedItem is ContaPR selecionadoEditar)
            {
                AbrirEditor(selecionadoEditar);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Delete && ListaContasPR.SelectedItem is ContaPR selecionadoExcluir)
            {
                e.Handled = true;
                await ConfirmarEExcluirContaPRAsync(selecionadoExcluir);
            }
        }

        private async Task ConfirmarEExcluirContaPRAsync(ContaPR conta)
        {
            try
            {
                var futuras = ContasPRService.ObterParcelasFuturasRelacionadas(conta.ContasPRUuid);
                string avisoQuitado = conta.EstaQuitado
                    ? "\n\n[!] Esta parcela já está baixada: o lançamento correspondente na Conta Corrente também será estornado."
                    : string.Empty;

                if (futuras.Count > 0)
                {
                    int quitadasFuturas = futuras.Count(f => f.EstaQuitado);
                    string avisoQuitadasFuturas = quitadasFuturas > 0
                        ? $"\n[!] Atenção: {quitadasFuturas} parcela(s) futura(s) já está(ão) baixada(s) e também terão seus lançamentos estornados."
                        : string.Empty;

                    var dialog = new ContentDialog
                    {
                        Title = "Excluir parcela vinculada",
                        Content = $"A conta \"{conta.Descricao}\" ({conta.ParcelaFormatada} - Venc. {conta.DataVencimentoFormatada}) possui {futuras.Count} parcela(s) futura(s) relacionada(s).\n\n" +
                                  "O que deseja apagar?\n" +
                                  "• Somente esta: apaga apenas a parcela selecionada.\n" +
                                  $"• Esta e as futuras ({1 + futuras.Count} no total): apaga a parcela selecionada e todas as parcelas seguintes.{avisoQuitado}{avisoQuitadasFuturas}",
                        PrimaryButtonText = "Somente esta",
                        SecondaryButtonText = $"Esta e as {futuras.Count} futuras",
                        CloseButtonText = "Cancelar",
                        DefaultButton = ContentDialogButton.Close,
                        XamlRoot = this.XamlRoot
                    };

                    var resultado = await dialog.ShowAsync();
                    if (resultado == ContentDialogResult.None)
                        return;

                    bool excluirTodasFuturas = resultado == ContentDialogResult.Secondary;
                    ContasPRService.ExcluirContaPR(conta.ContasPRUuid, excluirTodasFuturas);
                    CarregarTitulos();
                }
                else
                {
                    var dialog = new ContentDialog
                    {
                        Title = "Confirmar exclusão",
                        Content = $"Deseja realmente apagar a conta \"{conta.Descricao}\" (Parc. {conta.ParcelaFormatada} - Venc. {conta.DataVencimentoFormatada} - {conta.ValorFormatado})?{avisoQuitado}",
                        PrimaryButtonText = "Sim, apagar",
                        CloseButtonText = "Cancelar",
                        DefaultButton = ContentDialogButton.Close,
                        XamlRoot = this.XamlRoot
                    };

                    var resultado = await dialog.ShowAsync();
                    if (resultado != ContentDialogResult.Primary)
                        return;

                    ContasPRService.ExcluirContaPR(conta.ContasPRUuid, excluirFuturas: false);
                    CarregarTitulos();
                }
            }
            catch (Exception ex)
            {
                TxtTotalRegistros.Text = $"ERRO AO EXCLUIR: {ex.Message}";
            }
        }

        private void AbrirEditor(ContaPR contaPR)
        {
            var janela = new ContaPREditWindow(contaPR);
            janela.Closed += (s, ev) => CarregarTitulos();
            UIThemeHelper.AbrirModal(janela);
        }

        private void TxtData_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoData || sender is not TextBox tb) return;

            _formatandoData = true;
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
            _formatandoData = false;
        }
    }
}