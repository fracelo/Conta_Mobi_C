using ContaMobi.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Globalization;
using Windows.UI;

namespace ContaMobi.Views
{
    public sealed partial class FaturasCartaoPage : Page
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private bool _carregandoFiltros = true;

        public FaturasCartaoPage()
        {
            this.InitializeComponent();
            this.Loaded += FaturasCartaoPage_Loaded;
        }

        private void FaturasCartaoPage_Loaded(object sender, RoutedEventArgs e)
        {
            CarregarComboCartoes();
            CarregarFaturas();
        }

        private void CarregarComboCartoes()
        {
            _carregandoFiltros = true;

            string? cartaoAnterior = (CboFiltroCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();

            var cartoes = CartaoCreditoMovimentoService.ListarTodosCartoes();
            CboFiltroCartao.Items.Clear();
            CboFiltroCartao.Items.Add(new ComboBoxItem { Content = "[ TODOS OS CARTOES ]", Tag = string.Empty });

            ComboBoxItem? itemSel = CboFiltroCartao.Items[0] as ComboBoxItem;
            foreach (var c in cartoes)
            {
                string sufixo = c.Ativo ? string.Empty : " [INATIVO]";
                var item = new ComboBoxItem
                {
                    Content = $"{c.NomeExibicao}{sufixo}",
                    Tag = c.CartaoUuid
                };
                CboFiltroCartao.Items.Add(item);

                if (!string.IsNullOrEmpty(cartaoAnterior) &&
                    string.Equals(cartaoAnterior, c.CartaoUuid, StringComparison.OrdinalIgnoreCase))
                {
                    itemSel = item;
                }
            }

            CboFiltroCartao.SelectedItem = itemSel;
            _carregandoFiltros = false;
        }

        private void CarregarFaturas()
        {
            TxtMensagem.Visibility = Visibility.Collapsed;

            try
            {
                string? cartaoUuid = (CboFiltroCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string modo = (CboFiltroModo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ATUAIS_ATRASADAS";

                var resumo = CartaoCreditoFaturaService.ListarFaturas(
                    string.IsNullOrWhiteSpace(cartaoUuid) ? null : cartaoUuid,
                    modo);

                TxtResumoEmAberto.Text = resumo.TotalFaturasEmAberto.ToString("C2", _cultura);
                TxtResumoAtrasado.Text = resumo.TotalFaturasAtrasadas.ToString("C2", _cultura);
                TxtResumoPago.Text = resumo.TotalPagoPeriodo.ToString("C2", _cultura);
                TxtResumoQtd.Text = resumo.QuantidadeFaturas.ToString();

                ListaFaturas.ItemsSource = resumo.Registros;
                TxtSemRegistros.Visibility = resumo.Registros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                TxtRodapeInfo.Text = $"Faturas listadas: {resumo.QuantidadeFaturas}";
            }
            catch (Exception ex)
            {
                ExibirMensagem($"> [ERRO AO CARREGAR FATURAS]: {ex.Message}", true);
            }
        }

        private void Filtros_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_carregandoFiltros) return;
            CarregarFaturas();
        }

        private void BtnAtualizar_Click(object sender, RoutedEventArgs e)
        {
            CarregarComboCartoes();
            CarregarFaturas();
        }

        private void BtnConsultar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not FaturaCartaoGridItem item)
                return;

            var janela = new FaturaDetalhesWindow(item.FaturaUuid);
            janela.Activate();
        }

        private void BtnPagar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not FaturaCartaoGridItem item)
                return;

            if (!item.PodePagar)
            {
                ExibirMensagem($"> [AVISO] {item.MotivoBloqueioPagamento}", true);
                return;
            }

            var janela = new FaturaPagamentoWindow(item.FaturaUuid);
            janela.Closed += (_, _) =>
            {
                CarregarFaturas();
            };
            janela.Activate();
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