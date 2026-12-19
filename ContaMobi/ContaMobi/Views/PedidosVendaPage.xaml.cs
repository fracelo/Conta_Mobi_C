using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace ContaMobi.Views
{
    public sealed partial class PedidosVendaPage : Page
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private bool _formatandoData = false;

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        public PedidosVendaPage()
        {
            this.InitializeComponent();
            this.Loaded += (s, e) =>
            {
                PedidoVendaService.GarantirTabelasPedidosVenda();
                CarregarPedidos();
            };
        }

        public void CarregarPedidos()
        {
            if (!this.IsLoaded || ListaPedidos == null)
                return;

            try
            {
                DateTime? dtIni = null;
                DateTime? dtFim = null;

                if (DateTime.TryParseExact(TxtDataInicio.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime parsedIni))
                    dtIni = parsedIni;

                if (DateTime.TryParseExact(TxtDataFim.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime parsedFim))
                    dtFim = parsedFim;

                string busca = TxtBusca.Text.Trim();

                var resumo = PedidoVendaService.ListarPedidos(dtIni, dtFim, busca: busca);
                ListaPedidos.ItemsSource = resumo.Registros;

                TxtResumoRodape.Text =
                    $"PEDIDOS: {resumo.Registros.Count}  |  " +
                    $"BRUTO: {resumo.TotalBruto.ToString("C2", _cultura)}  |  " +
                    $"DESC.: {resumo.TotalDescontos.ToString("C2", _cultura)}  |  " +
                    $"LIQUIDO: {resumo.TotalLiquido.ToString("C2", _cultura)}";
            }
            catch (Exception ex)
            {
                TxtResumoRodape.Text = $"ERRO: {ex.Message}";
            }
        }

        private async void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                AbrirEditor(pedidoVendaUuid: null);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.F3)
            {
                CarregarPedidos();
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.S)
            {
                var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
                var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
                if (ctrl && shift)
                {
                    e.Handled = true;
                    await ImportarPlanilhaShopeeAsync();
                }
            }
        }

        private async void BtnImportarShopee_Click(object sender, RoutedEventArgs e)
        {
            await ImportarPlanilhaShopeeAsync();
        }

        private async Task ImportarPlanilhaShopeeAsync()
        {
            try
            {
                var picker = new FileOpenPicker();
                picker.SuggestedStartLocation = PickerLocationId.Downloads;
                picker.FileTypeFilter.Add(".xlsx");

                IntPtr hwnd = GetActiveWindow();
                if (hwnd != IntPtr.Zero)
                {
                    InitializeWithWindow.Initialize(picker, hwnd);
                }

                var file = await picker.PickSingleFileAsync();
                if (file == null)
                    return;

                var res = ImportacaoShopeeService.ImportarPlanilhaXlsx(file.Path);
                CarregarPedidos();

                var dialog = new ContentDialog
                {
                    Title = "IMPORTACAO DE PEDIDOS SHOPEE CONCLUIDA",
                    Content =
                        $"Linhas lidas na planilha: {res.TotalLinhasPlanilha}\n" +
                        $"Pedidos de venda importados: {res.Importados}\n" +
                        $"Itens de pedido gravados: {res.ItensImportados}\n" +
                        $"Valor líquido total importado: {res.TotalValorLiquidoImportado.ToString("C2", _cultura)}\n\n" +
                        $"Contas a Receber criadas: {res.ContasPRCriadas}\n" +
                        $"Contas a Receber já existentes (vinculadas): {res.ContasPRJaExistentes}\n" +
                        $"Já baixados no Caixa (ignorados no financeiro): {res.IgnoradosJaNoCaixa}\n\n" +
                        $"Pedidos já existentes (ignorados): {res.IgnoradosJaExistentes}\n" +
                        $"Linhas agrupadas no mesmo pedido: {res.IgnoradosDuplicadosPlanilha}\n" +
                        $"Ignorados por status (Cancelado / Não pago): {res.IgnoradosPorStatus}\n" +
                        $"Ignorados sem data prevista de envio: {res.IgnoradosSemDataEnvio}" +
                        (res.ProdutosCriadosAutomaticamente > 0
                            ? $"\nProdutos novos cadastrados automaticamente: {res.ProdutosCriadosAutomaticamente}"
                            : string.Empty),
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };

                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "ERRO NA IMPORTACAO SHOPEE",
                    Content = ex.Message,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private void TxtData_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoData || sender is not TextBox tb)
                return;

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

            if (this.IsLoaded && (digitos.Length == 0 || digitos.Length == 8))
                CarregarPedidos();
        }

        private void TxtBusca_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (this.IsLoaded) CarregarPedidos();
        }

        private void BtnBuscar_Click(object sender, RoutedEventArgs e) => CarregarPedidos();

        private void BtnInserir_Click(object sender, RoutedEventArgs e) => AbrirEditor(pedidoVendaUuid: null);

        private void BtnEditarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is PedidoVenda pedido)
                AbrirEditor(pedido.PedidoVendaUuid);
        }

        private async void BtnExcluirLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is PedidoVenda pedido)
                await ConfirmarEExcluirAsync(pedido);
        }

        private void ListaPedidos_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (ListaPedidos.SelectedItem is PedidoVenda selecionado)
                AbrirEditor(selecionado.PedidoVendaUuid);
        }

        private async void ListaPedidos_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                AbrirEditor(pedidoVendaUuid: null);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Enter && ListaPedidos.SelectedItem is PedidoVenda selecionadoEditar)
            {
                AbrirEditor(selecionadoEditar.PedidoVendaUuid);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Delete && ListaPedidos.SelectedItem is PedidoVenda selecionadoExcluir)
            {
                e.Handled = true;
                await ConfirmarEExcluirAsync(selecionadoExcluir);
            }
        }

        private async Task ConfirmarEExcluirAsync(PedidoVenda pedido)
        {
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "CONFIRMAR EXCLUSAO",
                    Content = $"Deseja realmente excluir o pedido \"{pedido.Descricao}\" ({pedido.ValorLiquidoFormatado})?\n\n" +
                              "O título em aberto vinculado no Contas a Receber também será removido.",
                    PrimaryButtonText = "Sim, excluir",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                var res = await dialog.ShowAsync();
                if (res != ContentDialogResult.Primary)
                    return;

                PedidoVendaService.ExcluirPedidoVenda(pedido.PedidoVendaUuid);
                CarregarPedidos();
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "NAO FOI POSSIVEL EXCLUIR",
                    Content = ex.Message,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private void AbrirEditor(string? pedidoVendaUuid)
        {
            var janela = new PedidoVendaEditWindow(pedidoVendaUuid);
            janela.Closed += (s, ev) => CarregarPedidos();
            UIThemeHelper.AbrirModal(janela);
        }
    }
}