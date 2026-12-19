using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Globalization;
using System.Linq;
using Windows.Graphics;
using Windows.System;

namespace ContaMobi.Views
{
    public sealed partial class ProdutoEditWindow : Window
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private readonly bool _ehEdicao;
        private readonly string _produtoUuid;
        private string _usuarioUuid = string.Empty;
        private bool _formatandoData = false;
        private bool _formatandoMoeda = false;

        public bool SalvoComSucesso { get; private set; }

        public ProdutoEditWindow(string? produtoUuid = null)
        {
            this.InitializeComponent();
            UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(740, 500));

            if (this.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsMaximizable = false;
            }

            _ehEdicao = !string.IsNullOrWhiteSpace(produtoUuid);
            _produtoUuid = _ehEdicao ? produtoUuid! : Guid.NewGuid().ToString();

            TxtDataUpdate.TextChanged += TxtDataUpdate_TextChanged;

            CarregarCategorias();
            ConfigurarModo();
        }

        private void ConfigurarModo()
        {
            _formatandoMoeda = true;
            try
            {
                if (_ehEdicao)
                {
                    this.Title = "CONTA MOBI // EDITAR PRODUTO";
                    TxtTituloModal.Text = "[ EDITAR PRODUTO // ALTERACAO DE CADASTRO ]";
                    TxtSubtituloModal.Text = "ALTERE OS DADOS DESEJADOS E CLIQUE EM SALVAR";

                    var produto = ProdutoService.ObterPorUuid(_produtoUuid);
                    if (produto != null)
                    {
                        _usuarioUuid = produto.UsuarioUuid;
                        TxtDescricao.Text = produto.Descricao;
                        TxtCodigoInterno.Text = produto.CodigoInterno ?? string.Empty;
                        TxtCodigoExterno.Text = produto.CodigoExterno ?? string.Empty;
                        TxtCodigoBarras.Text = produto.CodigoBarras ?? string.Empty;
                        TxtValorCompra.Text = produto.ValorCompra.ToString("N2", _cultura);
                        TxtValorVenda.Text = produto.ValorVenda.ToString("N2", _cultura);
                        TxtValorLiquido.Text = produto.ValorLiquido.ToString("N2", _cultura);
                        TxtDataUpdate.Text = DateTime.Today.ToString("dd/MM/yyyy");

                        SelecionarCategoriaNoCombo(produto.CategoriaProUuid);
                    }
                }
                else
                {
                    this.Title = "CONTA MOBI // NOVO PRODUTO";
                    TxtTituloModal.Text = "[ NOVO PRODUTO // CADASTRO ]";
                    TxtSubtituloModal.Text = "PREENCHA OS DADOS DO PRODUTO (CODIGOS INTERNO E EXTERNO SAO UNICOS)";
                    TxtValorCompra.Text = "0,00";
                    TxtValorVenda.Text = "0,00";
                    TxtValorLiquido.Text = "0,00";
                    TxtDataUpdate.Text = DateTime.Today.ToString("dd/MM/yyyy");
                }
            }
            finally
            {
                _formatandoMoeda = false;
            }
        }

        private void CarregarCategorias(string? selecionarUuid = null)
        {
            var categorias = ProdutoService.ListarCategorias();
            CboCategoria.Items.Clear();

            CboCategoria.Items.Add(new ComboBoxItem
            {
                Content = "(Sem categoria)",
                Tag = string.Empty
            });

            foreach (var cat in categorias)
            {
                CboCategoria.Items.Add(new ComboBoxItem
                {
                    Content = cat.Descricao,
                    Tag = cat.CategoriaProUuid
                });
            }

            if (!string.IsNullOrWhiteSpace(selecionarUuid))
                SelecionarCategoriaNoCombo(selecionarUuid);
            else if (CboCategoria.Items.Count > 0)
                CboCategoria.SelectedIndex = 0;
        }

        private void SelecionarCategoriaNoCombo(string? categoriaProUuid)
        {
            if (string.IsNullOrWhiteSpace(categoriaProUuid))
            {
                if (CboCategoria.Items.Count > 0) CboCategoria.SelectedIndex = 0;
                return;
            }

            for (int i = 0; i < CboCategoria.Items.Count; i++)
            {
                if (CboCategoria.Items[i] is ComboBoxItem item &&
                    string.Equals(item.Tag?.ToString(), categoriaProUuid, StringComparison.OrdinalIgnoreCase))
                {
                    CboCategoria.SelectedIndex = i;
                    return;
                }
            }

            if (CboCategoria.Items.Count > 0)
                CboCategoria.SelectedIndex = 0;
        }

        private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                this.Close();
            }
        }

        private void TxtMoeda_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                tb.SelectionStart = tb.Text.Length;
                tb.SelectionLength = 0;
            }
        }

        private void TxtMoeda_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoMoeda || sender is not TextBox tb)
                return;

            _formatandoMoeda = true;
            try
            {
                string digitos = new string(tb.Text.Where(char.IsDigit).ToArray());

                // Limite compatível com decimal(12,2) -> até 12 dígitos no total
                if (digitos.Length > 12)
                    digitos = digitos.Substring(0, 12);

                decimal valor = 0m;
                if (long.TryParse(digitos, out long centavos))
                    valor = centavos / 100m;

                string formatado = valor.ToString("N2", _cultura);
                if (tb.Text != formatado)
                {
                    tb.Text = formatado;
                }
                tb.SelectionStart = tb.Text.Length;
            }
            finally
            {
                _formatandoMoeda = false;
            }
        }

        private async void BtnNovaCategoria_Click(object sender, RoutedEventArgs e)
        {
            var txtNomeCat = new TextBox
            {
                PlaceholderText = "Ex.: Cosmeticos, Gel Massagem, Consumo...",
                MaxLength = 60
            };

            var dialog = new ContentDialog
            {
                Title = "NOVA CATEGORIA DE PRODUTO",
                Content = txtNomeCat,
                PrimaryButtonText = "Salvar",
                CloseButtonText = "Cancelar",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.Content.XamlRoot
            };

            var res = await dialog.ShowAsync();
            if (res != ContentDialogResult.Primary)
                return;

            try
            {
                var criada = ProdutoService.SalvarCategoria(txtNomeCat.Text, _usuarioUuid);
                CarregarCategorias(criada.CategoriaProUuid);
                OcultarErro();
            }
            catch (Exception ex)
            {
                MostrarErro(ex.Message);
            }
        }

        private void BtnSalvar_Click(object sender, RoutedEventArgs e)
        {
            OcultarErro();

            try
            {
                if (!TryParseMoeda(TxtValorCompra.Text, out decimal valorCompra))
                    throw new InvalidOperationException("Valor de Compra inválido.");

                if (!TryParseMoeda(TxtValorVenda.Text, out decimal valorVenda))
                    throw new InvalidOperationException("Valor de Venda inválido.");

                if (!TryParseMoeda(TxtValorLiquido.Text, out decimal valorLiquido))
                    throw new InvalidOperationException("Valor Líquido inválido.");

                if (!DateTime.TryParseExact(TxtDataUpdate.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dataUpdate))
                    dataUpdate = DateTime.Today;

                string? categoriaUuid = (CboCategoria.SelectedItem as ComboBoxItem)?.Tag?.ToString();

                var produto = new Produto
                {
                    ProdutoUuid = _produtoUuid,
                    UsuarioUuid = _usuarioUuid,
                    CategoriaProUuid = string.IsNullOrWhiteSpace(categoriaUuid) ? null : categoriaUuid,
                    CodigoInterno = TxtCodigoInterno.Text.Trim(),
                    CodigoExterno = TxtCodigoExterno.Text.Trim(),
                    CodigoBarras = TxtCodigoBarras.Text.Trim(),
                    Descricao = TxtDescricao.Text.Trim(),
                    ValorCompra = valorCompra,
                    ValorVenda = valorVenda,
                    ValorLiquido = valorLiquido,
                    DataUpdate = dataUpdate
                };

                ProdutoService.SalvarProduto(produto, _ehEdicao);
                SalvoComSucesso = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MostrarErro(ex.Message);
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => this.Close();

        private bool TryParseMoeda(string texto, out decimal valor)
        {
            valor = 0m;
            if (string.IsNullOrWhiteSpace(texto))
                return true;

            string limpo = texto.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            return decimal.TryParse(limpo, NumberStyles.Any, _cultura, out valor) ||
                   decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.InvariantCulture, out valor);
        }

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

        private void TxtDataUpdate_TextChanged(object sender, TextChangedEventArgs e)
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