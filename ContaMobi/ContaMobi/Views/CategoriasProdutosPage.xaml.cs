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
    public sealed partial class CategoriasProdutosPage : Page
    {
        public CategoriasProdutosPage()
        {
            this.InitializeComponent();
            this.Loaded += (s, e) =>
            {
                ProdutoService.GarantirTabelasProdutos();
                CarregarCategorias();
            };
        }

        public void CarregarCategorias()
        {
            if (!this.IsLoaded || ListaCategorias == null)
                return;

            try
            {
                string busca = TxtBusca.Text.Trim();
                var categorias = ProdutoService.ListarCategorias(busca);
                ListaCategorias.ItemsSource = categorias;
                TxtTotalRegistros.Text = $"CATEGORIAS: {categorias.Count}";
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
                AbrirEditor(categoriaProUuid: null);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.F3)
            {
                CarregarCategorias();
                e.Handled = true;
            }
        }

        private void TxtBusca_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (this.IsLoaded) CarregarCategorias();
        }

        private void BtnBuscar_Click(object sender, RoutedEventArgs e) => CarregarCategorias();

        private void BtnInserir_Click(object sender, RoutedEventArgs e) => AbrirEditor(categoriaProUuid: null);

        private void BtnEditarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is CategoriaProduto categoria)
                AbrirEditor(categoria.CategoriaProUuid);
        }

        private async void BtnExcluirLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is CategoriaProduto categoria)
                await ConfirmarEExcluirAsync(categoria);
        }

        private void ListaCategorias_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (ListaCategorias.SelectedItem is CategoriaProduto selecionada)
                AbrirEditor(selecionada.CategoriaProUuid);
        }

        private async void ListaCategorias_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                AbrirEditor(categoriaProUuid: null);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Enter && ListaCategorias.SelectedItem is CategoriaProduto selecionadaEditar)
            {
                AbrirEditor(selecionadaEditar.CategoriaProUuid);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Delete && ListaCategorias.SelectedItem is CategoriaProduto selecionadaExcluir)
            {
                e.Handled = true;
                await ConfirmarEExcluirAsync(selecionadaExcluir);
            }
        }

        private async Task ConfirmarEExcluirAsync(CategoriaProduto categoria)
        {
            try
            {
                int qtdProdutos = ProdutoService.ContarProdutosNaCategoria(categoria.CategoriaProUuid);
                string avisoVinculo = qtdProdutos > 0
                    ? $"\n\n[!] Atenção: {qtdProdutos} produto(s) estão vinculados a esta categoria e ficarão sem categoria."
                    : string.Empty;

                var dialog = new ContentDialog
                {
                    Title = "CONFIRMAR EXCLUSAO",
                    Content = $"Deseja realmente excluir a categoria \"{categoria.Descricao}\"?{avisoVinculo}",
                    PrimaryButtonText = "Sim, excluir",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                var res = await dialog.ShowAsync();
                if (res != ContentDialogResult.Primary)
                    return;

                ProdutoService.ExcluirCategoria(categoria.CategoriaProUuid);
                CarregarCategorias();
            }
            catch (Exception ex)
            {
                TxtTotalRegistros.Text = $"ERRO AO EXCLUIR: {ex.Message}";
            }
        }

        private void AbrirEditor(string? categoriaProUuid)
        {
            var janela = new CategoriaProdutoEditWindow(categoriaProUuid);
            janela.Closed += (s, ev) => CarregarCategorias();
            UIThemeHelper.AbrirModal(janela);
        }
    }
}