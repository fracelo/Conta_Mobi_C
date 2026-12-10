using ContaMobi.Data;
using ContaMobi.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using Windows.System;
using Windows.UI;

namespace ContaMobi.Views
{
    public sealed partial class FaturasCartaoPage : Page
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private bool _carregandoFiltros = true;

        // Snapshot das faturas exibidas para impressão em PDF
        private List<FaturaCartaoGridItem> _ultimasFaturas = new();
        private string _ultimoCartaoNome = "[ TODOS OS CARTOES ]";
        private string _ultimoModoNome = "ATUAIS E ATRASADAS (PADRAO)";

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
                var itemCartao = CboFiltroCartao.SelectedItem as ComboBoxItem;
                var itemModo = CboFiltroModo.SelectedItem as ComboBoxItem;

                string? cartaoUuid = itemCartao?.Tag?.ToString();
                string modo = itemModo?.Tag?.ToString() ?? "ATUAIS_ATRASADAS";

                var resumo = CartaoCreditoFaturaService.ListarFaturas(
                    string.IsNullOrWhiteSpace(cartaoUuid) ? null : cartaoUuid,
                    modo);

                _ultimasFaturas = resumo.Registros;
                _ultimoCartaoNome = itemCartao?.Content?.ToString() ?? "[ TODOS OS CARTOES ]";
                _ultimoModoNome = itemModo?.Content?.ToString() ?? "ATUAIS E ATRASADAS";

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

        private async void BtnImprimirFaturas_Click(object sender, RoutedEventArgs e)
        {
            CarregarFaturas();

            if (_ultimasFaturas.Count == 0)
            {
                ExibirMensagem("> [AVISO] Nenhuma fatura listada no filtro atual para gerar PDF.", true);
                return;
            }

            await AbrirFaturasNoVisualizadorAsync(
                _ultimasFaturas,
                titulo: "FATURAS DE CARTOES",
                subtitulo: $"{_ultimoCartaoNome} | {_ultimoModoNome} ({_ultimasFaturas.Count} fatura(s))",
                nomeArquivoSugerido: $"FaturasCartao_{DateTime.Now:yyyyMMdd_HHmm}");
        }

        private async void BtnPdfLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not FaturaCartaoGridItem item)
                return;

            string compLimpa = (item.CompetenciaFormatada ?? string.Empty).Replace("/", "-");

            await AbrirFaturasNoVisualizadorAsync(
                new List<FaturaCartaoGridItem> { item },
                titulo: $"FATURA {item.CompetenciaFormatada}",
                subtitulo: $"{item.NomeCartao} | Vencimento: {item.VencimentoFormatado} | {item.SituacaoExibicao}",
                nomeArquivoSugerido: $"Fatura_{compLimpa}_{DateTime.Now:yyyyMMdd}");
        }

        private async System.Threading.Tasks.Task AbrirFaturasNoVisualizadorAsync(
            List<FaturaCartaoGridItem> faturas,
            string titulo,
            string subtitulo,
            string nomeArquivoSugerido)
        {
            try
            {
                string caminhoTempPdf = FaturaCartaoPdfService.GerarFaturasPdf(new ParametrosFaturasPdf
                {
                    FiltroCartaoNome = _ultimoCartaoNome,
                    FiltroModoNome = _ultimoModoNome,
                    Faturas = faturas
                });

                Frame.Navigate(typeof(VisualizadorPdfPage), new ParametrosVisualizadorPdf
                {
                    Titulo = titulo,
                    Subtitulo = subtitulo,
                    NomeArquivoSugerido = nomeArquivoSugerido,
                    CaminhoArquivoTemp = caminhoTempPdf
                });
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "ERRO AO GERAR FATURA PDF",
                    Content = $"Nao foi possivel gerar o arquivo PDF:\n{ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F6)
            {
                BtnImprimirFaturas_Click(sender, new RoutedEventArgs());
                e.Handled = true;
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