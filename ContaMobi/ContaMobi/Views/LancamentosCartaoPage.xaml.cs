using ContaMobi.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Globalization;
using Windows.UI;

namespace ContaMobi.Views
{
    public sealed partial class LancamentosCartaoPage : Page
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private bool _carregandoFiltros = true;

        public LancamentosCartaoPage()
        {
            this.InitializeComponent();
            this.Loaded += LancamentosCartaoPage_Loaded;
        }

        private void LancamentosCartaoPage_Loaded(object sender, RoutedEventArgs e)
        {
            CarregarFiltros();
            CarregarDados();
        }

        private void CarregarFiltros()
        {
            _carregandoFiltros = true;

            string? cartaoSelecionadoAnterior = (CboFiltroCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            string? compSelecionadaAnterior = (CboFiltroCompetencia.SelectedItem as ComboBoxItem)?.Tag?.ToString();

            var cartoes = CartaoCreditoMovimentoService.ListarTodosCartoes();
            CboFiltroCartao.Items.Clear();
            CboFiltroCartao.Items.Add(new ComboBoxItem { Content = "[ TODOS OS CARTOES ]", Tag = string.Empty });

            ComboBoxItem? itemCartaoSel = CboFiltroCartao.Items[0] as ComboBoxItem;
            foreach (var c in cartoes)
            {
                string sufixo = c.Ativo ? string.Empty : " [INATIVO]";
                var item = new ComboBoxItem
                {
                    Content = $"{c.NomeExibicao}{sufixo}",
                    Tag = c.CartaoUuid
                };
                CboFiltroCartao.Items.Add(item);

                if (!string.IsNullOrEmpty(cartaoSelecionadoAnterior) &&
                    string.Equals(cartaoSelecionadoAnterior, c.CartaoUuid, StringComparison.OrdinalIgnoreCase))
                {
                    itemCartaoSel = item;
                }
            }
            CboFiltroCartao.SelectedItem = itemCartaoSel;

            RecarregarComboCompetencias(cartaoSelecionadoAnterior, compSelecionadaAnterior);

            _carregandoFiltros = false;
        }

        private void RecarregarComboCompetencias(string? cartaoUuid, string? compSelecionadaAnterior = null)
        {
            var competencias = CartaoCreditoMovimentoService.ListarCompetenciasExistentes(cartaoUuid);

            CboFiltroCompetencia.Items.Clear();
            CboFiltroCompetencia.Items.Add(new ComboBoxItem { Content = "[ TODAS AS FATURAS ]", Tag = string.Empty });

            ComboBoxItem? itemCompSel = CboFiltroCompetencia.Items[0] as ComboBoxItem;
            foreach (var comp in competencias)
            {
                string rotulo = comp;
                if (DateTime.TryParseExact(comp + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                {
                    rotulo = $"{dt:MM/yyyy} - {dt.ToString("MMM", _cultura).ToUpperInvariant()}";
                }

                var item = new ComboBoxItem { Content = rotulo, Tag = comp };
                CboFiltroCompetencia.Items.Add(item);

                if (!string.IsNullOrEmpty(compSelecionadaAnterior) &&
                    string.Equals(compSelecionadaAnterior, comp, StringComparison.OrdinalIgnoreCase))
                {
                    itemCompSel = item;
                }
            }
            CboFiltroCompetencia.SelectedItem = itemCompSel;
        }

        private void CarregarDados()
        {
            TxtMensagem.Visibility = Visibility.Collapsed;

            try
            {
                string? cartaoUuid = (CboFiltroCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string? mesAno = (CboFiltroCompetencia.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string? busca = TxtBusca.Text;

                var resumo = CartaoCreditoMovimentoService.ListarLancamentos(
                    string.IsNullOrWhiteSpace(cartaoUuid) ? null : cartaoUuid,
                    string.IsNullOrWhiteSpace(mesAno) ? null : mesAno,
                    busca);

                TxtResumoLimiteTotal.Text = resumo.TotalLimiteGeral.ToString("C2", _cultura);
                TxtResumoLimiteUtilizado.Text = resumo.TotalLimiteUtilizado.ToString("C2", _cultura);
                TxtResumoLimiteDisponivel.Text = resumo.TotalLimiteDisponivel.ToString("C2", _cultura);
                TxtResumoLimiteDisponivel.Foreground = resumo.TotalLimiteDisponivel >= 0m
                    ? new SolidColorBrush(Color.FromArgb(255, 0, 255, 102))
                    : new SolidColorBrush(Color.FromArgb(255, 255, 85, 85));

                TxtResumoTotalFiltro.Text = resumo.TotalLancadoFiltro.ToString("C2", _cultura);

                ListaLancamentos.ItemsSource = resumo.Registros;
                TxtSemRegistros.Visibility = resumo.Registros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                TxtRodapeInfo.Text = $"Registros exibidos: {resumo.QuantidadeRegistros}";
            }
            catch (Exception ex)
            {
                ExibirMensagem($"> [ERRO AO CARREGAR LANCAMENTOS]: {ex.Message}", true);
            }
        }

        private void Filtros_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_carregandoFiltros) return;

            if (sender == CboFiltroCartao)
            {
                _carregandoFiltros = true;
                string? cartaoUuid = (CboFiltroCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                RecarregarComboCompetencias(string.IsNullOrWhiteSpace(cartaoUuid) ? null : cartaoUuid);
                _carregandoFiltros = false;
            }

            CarregarDados();
        }

        private void TxtBusca_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_carregandoFiltros) return;
            CarregarDados();
        }

        private void BtnAtualizar_Click(object sender, RoutedEventArgs e)
        {
            CarregarFiltros();
            CarregarDados();
        }

        private void BtnIncluir_Click(object sender, RoutedEventArgs e)
        {
            var cartoesAtivos = CartaoCreditoMovimentoService.ListarCartoesAtivos();
            if (cartoesAtivos.Count == 0)
            {
                ExibirMensagem("> [AVISO] Cadastre ao menos um cartao de credito ATIVO antes de lancar despesas.", true);
                return;
            }

            string? cartaoFiltro = (CboFiltroCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var janela = new LancamentoCartaoEditWindow(
                cartaoPreSelecionadoUuid: string.IsNullOrWhiteSpace(cartaoFiltro) ? null : cartaoFiltro);
            janela.Closed += (_, _) =>
            {
                CarregarFiltros();
                CarregarDados();
            };
            janela.Activate();
        }

        private void BtnEditarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not LancamentoCartaoGridItem item)
                return;

            try
            {
                var janela = new LancamentoCartaoEditWindow(
                    cartaoPreSelecionadoUuid: item.CartaoUuid,
                    lancamentoEditarUuid: item.LancamentoCartaoUuid);
                janela.Closed += (_, _) =>
                {
                    CarregarFiltros();
                    CarregarDados();
                };
                janela.Activate();
            }
            catch (Exception ex)
            {
                ExibirMensagem($"> [ERRO AO ABRIR EDICAO]: {ex.Message}", true);
            }
        }

        private async void BtnExcluirLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not LancamentoCartaoGridItem item)
                return;

            string avisoParcelas = item.EhParcelado
                ? $"\n\nATENCAO: Esta compra e parcelada ({item.NrParcelas}x). Todas as {item.NrParcelas} parcelas serao removidas das faturas e o valor total sera estornado ao limite do cartao."
                : "\n\nO valor sera removido da fatura e devolvido ao limite disponivel do cartao.";

            var dialog = new ContentDialog
            {
                Title = "CONFIRMAR EXCLUSAO DE LANCAMENTO",
                Content = $"Deseja excluir o lancamento \"{item.Descricao}\" ({item.ValorParcelaFormatado})?{avisoParcelas}",
                PrimaryButtonText = "SIM, EXCLUIR",
                CloseButtonText = "CANCELAR",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot
            };

            var resultado = await dialog.ShowAsync();
            if (resultado != ContentDialogResult.Primary)
                return;

            try
            {
                CartaoCreditoMovimentoService.ExcluirLancamentoOuGrupo(item.LancamentoCartaoUuid);
                CarregarFiltros();
                CarregarDados();
                ExibirMensagem("> Lancamento excluido e limite do cartao recomposto com sucesso.", false);
            }
            catch (Exception ex)
            {
                ExibirMensagem($"> [ERRO AO EXCLUIR]: {ex.Message}", true);
            }
        }

        private void ExibirMensagem(string msg, bool ehErro)
        {
            TxtMensagem.Text = msg;
            TxtMensagem.Foreground = ehErro
                ? new SolidColorBrush(Color.FromArgb(255, 255, 85, 85))
                : new SolidColorBrush(Color.FromArgb(255, 0, 255, 102));
            TxtMensagem.Visibility = Visibility.Visible;
        }
    }
}