using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using System;
using Windows.Graphics;
using Windows.System;

namespace ContaMobi.Views
{
    public sealed partial class CategoriaProdutoEditWindow : Window
    {
        private readonly bool _ehEdicao;
        private readonly string _categoriaProUuid;
        private string _usuarioUuid = string.Empty;

        public bool SalvoComSucesso { get; private set; }

        public CategoriaProdutoEditWindow(string? categoriaProUuid = null)
        {
            this.InitializeComponent();
            UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(460, 270));

            if (this.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsResizable = false;
                presenter.IsMaximizable = false;
            }

            _ehEdicao = !string.IsNullOrWhiteSpace(categoriaProUuid);
            _categoriaProUuid = _ehEdicao ? categoriaProUuid! : Guid.NewGuid().ToString();

            ConfigurarModo();
        }

        private void ConfigurarModo()
        {
            if (_ehEdicao)
            {
                this.Title = "CONTA MOBI // EDITAR CATEGORIA";
                TxtTituloModal.Text = "[ EDITAR CATEGORIA DE PRODUTO ]";

                var categoria = ProdutoService.ObterCategoriaPorUuid(_categoriaProUuid);
                if (categoria != null)
                {
                    _usuarioUuid = categoria.UsuarioUuid;
                    TxtDescricao.Text = categoria.Descricao;
                    TxtDescricao.SelectionStart = TxtDescricao.Text.Length;
                }
            }
            else
            {
                this.Title = "CONTA MOBI // NOVA CATEGORIA";
                TxtTituloModal.Text = "[ NOVA CATEGORIA DE PRODUTO ]";
            }
        }

        private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                this.Close();
            }
        }

        private void TxtDescricao_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                Salvar();
            }
        }

        private void BtnSalvar_Click(object sender, RoutedEventArgs e) => Salvar();

        private void Salvar()
        {
            OcultarErro();

            try
            {
                var categoria = new CategoriaProduto
                {
                    CategoriaProUuid = _categoriaProUuid,
                    UsuarioUuid = _usuarioUuid,
                    Descricao = TxtDescricao.Text.Trim()
                };

                ProdutoService.SalvarCategoria(categoria, _ehEdicao);
                SalvoComSucesso = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MostrarErro(ex.Message);
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => this.Close();

        private void MostrarErro(string mensagem)
        {
            TxtMensagemErro.Text = $"[!] {mensagem}";
            TxtMensagemErro.Visibility = Visibility.Visible;
        }

        private void OcultarErro()
        {
            TxtMensagemErro.Text = string.Empty;
            TxtMensagemErro.Visibility = Visibility.Collapsed;
        }
    }
}