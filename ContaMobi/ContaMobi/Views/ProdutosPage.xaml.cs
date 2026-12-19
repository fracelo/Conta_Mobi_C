using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Threading.Tasks;
using Windows.System;

namespace ContaMobi.Views
{
    public sealed partial class ProdutosPage : Page
    {
        public ProdutosPage()
        {
            this.InitializeComponent();
            this.Loaded += (s, e) =>
            {
                ProdutoService.GarantirTabelasProdutos();
                CarregarComboCategorias();
                CarregarProdutos();
            };
        }

        private void CarregarComboCategorias()
        {
            string? selecionadaAtual = (CboFiltroCategoria.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var categorias = ProdutoService.ListarCategorias();

            CboFiltroCategoria.Items.Clear();
            CboFiltroCategoria.Items.Add(new ComboBoxItem
            {
                Content = "TODAS AS CATEGORIAS",
                Tag = string.Empty,
                IsSelected = string.IsNullOrWhiteSpace(selecionadaAtual)
            });

            foreach (var cat in categorias)
            {
                CboFiltroCategoria.Items.Add(new ComboBoxItem
                {
                    Content = cat.Descricao,
                    Tag = cat.CategoriaProUuid,
                    IsSelected = string.Equals(cat.CategoriaProUuid, selecionadaAtual, StringComparison.OrdinalIgnoreCase)
                });
            }

            if (CboFiltroCategoria.SelectedIndex < 0 && CboFiltroCategoria.Items.Count > 0)
                CboFiltroCategoria.SelectedIndex = 0;
        }

        public void CarregarProdutos()
        {
            if (!this.IsLoaded || ListaProdutos == null)
                return;

            try
            {
                string? categoriaUuid = (CboFiltroCategoria.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string busca = TxtBusca.Text.Trim();

                var produtos = ProdutoService.ListarProdutos(categoriaUuid, busca);
                ListaProdutos.ItemsSource = produtos;
                TxtTotalRegistros.Text = $"PRODUTOS: {produtos.Count}";
            }
            catch (Exception ex)
            {
                TxtTotalRegistros.Text = $"ERRO: {ex.Message}";
            }
        }

        private void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                AbrirEditor(produtoUuid: null);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.F3)
            {
                CarregarProdutos();
                e.Handled = true;
            }
        }

        private void Filtro_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (this.IsLoaded) CarregarProdutos();
        }

        private void TxtBusca_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (this.IsLoaded) CarregarProdutos();
        }

        private void BtnBuscar_Click(object sender, RoutedEventArgs e) => CarregarProdutos();

        private void BtnInserir_Click(object sender, RoutedEventArgs e) => AbrirEditor(produtoUuid: null);

        private void BtnEditarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Produto produto)
                AbrirEditor(produto.ProdutoUuid);
        }

        private async void BtnExcluirLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Produto produto)
                await ConfirmarEExcluirAsync(produto);
        }

        private void ListaProdutos_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (ListaProdutos.SelectedItem is Produto selecionado)
                AbrirEditor(selecionado.ProdutoUuid);
        }

        private async void ListaProdutos_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                AbrirEditor(produtoUuid: null);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Enter && ListaProdutos.SelectedItem is Produto selecionadoEditar)
            {
                AbrirEditor(selecionadoEditar.ProdutoUuid);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Delete && ListaProdutos.SelectedItem is Produto selecionadoExcluir)
            {
                e.Handled = true;
                await ConfirmarEExcluirAsync(selecionadoExcluir);
            }
        }

        private async Task ConfirmarEExcluirAsync(Produto produto)
        {
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "CONFIRMAR EXCLUSAO",
                    Content = $"Deseja realmente excluir o produto \"{produto.Descricao}\" (Cód. Interno: {produto.CodigoInternoFormatado})?",
                    PrimaryButtonText = "Sim, excluir",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                var res = await dialog.ShowAsync();
                if (res != ContentDialogResult.Primary)
                    return;

                ProdutoService.ExcluirProduto(produto.ProdutoUuid);
                CarregarProdutos();
            }
            catch (Exception ex)
            {
                TxtTotalRegistros.Text = $"ERRO AO EXCLUIR: {ex.Message}";
            }
        }

        private void AbrirEditor(string? produtoUuid)
        {
            var janela = new ProdutoEditWindow(produtoUuid);
            janela.Closed += (s, ev) =>
            {
                CarregarComboCategorias();
                CarregarProdutos();
            };
            UIThemeHelper.AbrirModal(janela);
        }
    }
}