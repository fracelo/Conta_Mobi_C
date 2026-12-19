using ContaMobi.Data;
using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Windows.Graphics;
using Windows.System;

namespace ContaMobi.Views
{
    public sealed partial class PedidoVendaEditWindow : Window
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private readonly bool _ehEdicao;
        private readonly string _pedidoVendaUuid;
        private string _usuarioUuid = string.Empty;
        private bool _formatandoData = false;
        private bool _formatandoMoeda = false;
        private bool _atualizandoTextoBusca = false;

        private readonly ObservableCollection<PedidoVendaItem> _itens = new();
        private List<Produto> _produtosCatalogo = new();
        private List<Produto> _sugestoesAtuais = new();
        private Produto? _produtoSelecionado = null;

        public bool SalvoComSucesso { get; private set; }

        public PedidoVendaEditWindow(string? pedidoVendaUuid = null)
        {
            this.InitializeComponent();
            UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(1060, 740));

            _ehEdicao = !string.IsNullOrWhiteSpace(pedidoVendaUuid);
            _pedidoVendaUuid = _ehEdicao ? pedidoVendaUuid! : Guid.NewGuid().ToString();

            ListaItens.ItemsSource = _itens;

            CarregarCombos();
            ConfigurarModo();
            AtualizarVencimentoPrevisto();
            RecalcularPreviewItem();
            AtualizarRodapeTotais();
        }

        private void CarregarCombos()
        {
            using var db = new AppDbContext();

            // Entidades (Cliente e Intermediário)
            var entidades = db.Entidades
                .AsNoTracking()
                .OrderBy(e => e.NomeRazao)
                .ToList();

            CboEntidade.Items.Clear();
            CboIntermediario.Items.Clear();

            CboEntidade.Items.Add(new ComboBoxItem { Content = "(Nenhuma)", Tag = string.Empty });
            CboIntermediario.Items.Add(new ComboBoxItem { Content = "(Nenhum)", Tag = string.Empty });

            foreach (var ent in entidades)
            {
                string label = $"{ent.NomeRazao} [{ent.TipoEntidade}]";
                CboEntidade.Items.Add(new ComboBoxItem { Content = label, Tag = ent.EntidadeUuid });
                CboIntermediario.Items.Add(new ComboBoxItem { Content = label, Tag = ent.EntidadeUuid });
            }

            CboEntidade.SelectedIndex = 0;
            CboIntermediario.SelectedIndex = 0;

            // Categorias de Receita (Tipo == "C" e AceitaLancamento)
            var categoriasReceita = db.Categorias
                .AsNoTracking()
                .Where(c => c.Tipo == "C" && c.AceitaLancamento)
                .OrderBy(c => c.Descricao)
                .ToList();

            CboCategoriaReceita.Items.Clear();
            CboCategoriaReceita.Items.Add(new ComboBoxItem { Content = "(Automatica - Vendas de Produtos)", Tag = string.Empty });
            foreach (var cat in categoriasReceita)
            {
                CboCategoriaReceita.Items.Add(new ComboBoxItem { Content = cat.Descricao, Tag = cat.CategoriaUuid });
            }
            CboCategoriaReceita.SelectedIndex = 0;

            // Contas Correntes
            var contas = db.ContasCorrentes
                .AsNoTracking()
                .OrderBy(c => c.Descricao)
                .ToList();

            CboContaCorrente.Items.Clear();
            CboContaCorrente.Items.Add(new ComboBoxItem { Content = "(Nenhuma)", Tag = string.Empty });
            foreach (var cta in contas)
            {
                CboContaCorrente.Items.Add(new ComboBoxItem { Content = cta.Descricao, Tag = cta.ContaUuid });
            }
            CboContaCorrente.SelectedIndex = 0;

            // Catálogo de produtos em memória para busca instantânea (LIKE)
            _produtosCatalogo = ProdutoService.ListarProdutos();
        }

        private void ConfigurarModo()
        {
            if (_ehEdicao)
            {
                this.Title = "CONTA MOBI // EDITAR PEDIDO DE VENDA";
                TxtTituloModal.Text = "[ EDITAR PEDIDO DE VENDA // CABECALHO E ITENS ]";
                TxtSubtituloModal.Text = "ALTERE OS DADOS OU ITENS; O TITULO EM ABERTO NO CONTAS A RECEBER SERA ATUALIZADO";

                var pedido = PedidoVendaService.ObterPorUuid(_pedidoVendaUuid);
                if (pedido != null)
                {
                    _usuarioUuid = pedido.UsuarioUuid;
                    TxtDataEmissao.Text = pedido.DataEmissao.ToString("dd/MM/yyyy");
                    TxtNrPedidoExterno.Text = pedido.NrPedidoExterno ?? string.Empty;
                    TxtDescricao.Text = pedido.Descricao;
                    TxtPrazoDias.Text = pedido.PrazoPagamentoDias.ToString();

                    SelecionarPorTag(CboEntidade, pedido.EntidadeUuid);
                    SelecionarPorTag(CboIntermediario, pedido.IntermediarioUuid);
                    SelecionarPorTag(CboCategoriaReceita, pedido.CategoriaUuid);
                    SelecionarPorTag(CboContaCorrente, pedido.ContaUuid);

                    _itens.Clear();
                    foreach (var item in pedido.Itens)
                    {
                        _itens.Add(item);
                    }
                }
            }
            else
            {
                this.Title = "CONTA MOBI // NOVO PEDIDO DE VENDA";
                TxtTituloModal.Text = "[ NOVO PEDIDO DE VENDA // CABECALHO E ITENS ]";
                TxtDataEmissao.Text = DateTime.Today.ToString("dd/MM/yyyy");
                TxtNrPedidoExterno.Text = string.Empty;
                TxtPrazoDias.Text = "0";
            }
        }

        private static void SelecionarPorTag(ComboBox combo, string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                if (combo.Items.Count > 0) combo.SelectedIndex = 0;
                return;
            }

            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ComboBoxItem item &&
                    string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }

            if (combo.Items.Count > 0)
                combo.SelectedIndex = 0;
        }

        // =====================================================================
        // BUSCA DE PRODUTO EXPANDIDA LATERALMENTE (LIKE EM COD. INT, EXT E DESC)
        // =====================================================================

        private List<Produto> FiltrarProdutosLike(string? termoBruto)
        {
            string termo = (termoBruto ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(termo))
                return _produtosCatalogo.ToList();

            var palavras = termo.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return _produtosCatalogo
                .Where(p => palavras.All(pal =>
                    (!string.IsNullOrWhiteSpace(p.CodigoInterno) && p.CodigoInterno.Contains(pal, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.CodigoExterno) && p.CodigoExterno.Contains(pal, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.Descricao) && p.Descricao.Contains(pal, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.CodigoBarras) && p.CodigoBarras.Contains(pal, StringComparison.OrdinalIgnoreCase))))
                .ToList();
        }

        private void AbrirEAtualizarSugestoes(string? termo)
        {
            _sugestoesAtuais = FiltrarProdutosLike(termo);
            ListaSugestoesProduto.ItemsSource = _sugestoesAtuais;
            ListaSugestoesProduto.SelectedIndex = _sugestoesAtuais.Count > 0 ? 0 : -1;

            TxtQtdSugestoes.Text =
                $"PRODUTOS ENCONTRADOS: {_sugestoesAtuais.Count}  |  [SETAS]: NAVEGAR  |  [ENTER / CLIQUE]: SELECIONAR  |  [ESC]: FECHAR";

            PainelSugestoesProduto.Visibility = Visibility.Visible;
        }

        private void FecharSugestoes()
        {
            PainelSugestoesProduto.Visibility = Visibility.Collapsed;
        }

        private static string FormatarTextoProdutoSelecionado(Produto prod)
        {
            return string.IsNullOrWhiteSpace(prod.CodigoInterno)
                ? prod.Descricao
                : $"[{prod.CodigoInterno}] {prod.Descricao}";
        }

        private void AplicarProdutoSelecionado(Produto prod, bool preencherValorPadrao = true)
        {
            _produtoSelecionado = prod;

            _atualizandoTextoBusca = true;
            try
            {
                TxtBuscaProduto.Text = FormatarTextoProdutoSelecionado(prod);
                TxtBuscaProduto.SelectionStart = TxtBuscaProduto.Text.Length;
            }
            finally
            {
                _atualizandoTextoBusca = false;
            }

            FecharSugestoes();

            if (preencherValorPadrao)
            {
                _formatandoMoeda = true;
                try
                {
                    TxtItemValorVenda.Text = prod.ValorVenda.ToString("N2", _cultura);
                    TxtItemDesconto.Text = "0,00";
                    TxtItemAcrescimo.Text = "0,00";
                    if (string.IsNullOrWhiteSpace(TxtItemQtd.Text))
                        TxtItemQtd.Text = "1";
                }
                finally
                {
                    _formatandoMoeda = false;
                }
                RecalcularPreviewItem();
            }

            OcultarErro();
        }

        private void TxtBuscaProduto_GotFocus(object sender, RoutedEventArgs e)
        {
            string termo = _produtoSelecionado != null ? string.Empty : TxtBuscaProduto.Text;
            AbrirEAtualizarSugestoes(termo);
        }

        private void TxtBuscaProduto_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_atualizandoTextoBusca)
                return;

            _produtoSelecionado = null;
            AbrirEAtualizarSugestoes(TxtBuscaProduto.Text);
        }

        private void TxtBuscaProduto_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Down)
            {
                if (PainelSugestoesProduto.Visibility != Visibility.Visible)
                {
                    AbrirEAtualizarSugestoes(TxtBuscaProduto.Text);
                }
                else if (_sugestoesAtuais.Count > 0)
                {
                    int proximo = Math.Min(ListaSugestoesProduto.SelectedIndex + 1, _sugestoesAtuais.Count - 1);
                    ListaSugestoesProduto.SelectedIndex = proximo;
                    ListaSugestoesProduto.ScrollIntoView(_sugestoesAtuais[proximo]);
                }
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Up && PainelSugestoesProduto.Visibility == Visibility.Visible && _sugestoesAtuais.Count > 0)
            {
                int anterior = Math.Max(ListaSugestoesProduto.SelectedIndex - 1, 0);
                ListaSugestoesProduto.SelectedIndex = anterior;
                ListaSugestoesProduto.ScrollIntoView(_sugestoesAtuais[anterior]);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                string termo = TxtBuscaProduto.Text.Trim();

                // 1. Tenta código exato
                var exato = _produtosCatalogo.FirstOrDefault(p =>
                    string.Equals(p.CodigoInterno, termo, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.CodigoExterno, termo, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.CodigoBarras, termo, StringComparison.OrdinalIgnoreCase));

                if (exato != null)
                {
                    AplicarProdutoSelecionado(exato, preencherValorPadrao: true);
                    TxtItemQtd.Focus(FocusState.Programmatic);
                    return;
                }

                // 2. Seleciona o item destacado na lista de sugestões
                if (ListaSugestoesProduto.SelectedItem is Produto selecionado)
                {
                    AplicarProdutoSelecionado(selecionado, preencherValorPadrao: true);
                    TxtItemQtd.Focus(FocusState.Programmatic);
                    return;
                }

                if (_sugestoesAtuais.Count == 1)
                {
                    AplicarProdutoSelecionado(_sugestoesAtuais[0], preencherValorPadrao: true);
                    TxtItemQtd.Focus(FocusState.Programmatic);
                }
            }
            else if (e.Key == VirtualKey.Escape && PainelSugestoesProduto.Visibility == Visibility.Visible)
            {
                FecharSugestoes();
                e.Handled = true;
            }
        }

        private void BtnLupaProduto_Click(object sender, RoutedEventArgs e)
        {
            if (PainelSugestoesProduto.Visibility == Visibility.Visible)
            {
                FecharSugestoes();
            }
            else
            {
                string termo = _produtoSelecionado != null ? string.Empty : TxtBuscaProduto.Text;
                AbrirEAtualizarSugestoes(termo);
                TxtBuscaProduto.Focus(FocusState.Programmatic);
            }
        }

        private void BtnFecharSugestoes_Click(object sender, RoutedEventArgs e)
        {
            FecharSugestoes();
        }

        private void ListaSugestoesProduto_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is Produto prod)
            {
                AplicarProdutoSelecionado(prod, preencherValorPadrao: true);
                TxtItemQtd.Focus(FocusState.Programmatic);
            }
        }

        private void CampoExterno_GotFocus(object sender, RoutedEventArgs e)
        {
            FecharSugestoes();
        }

        // =====================================================================
        // EVENTOS DE CABEÇALHO E FORMATAÇÃO
        // =====================================================================

        private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                if (PainelSugestoesProduto.Visibility == Visibility.Visible)
                {
                    FecharSugestoes();
                }
                else
                {
                    this.Close();
                }
            }
        }

        private void TxtDataEmissao_TextChanged(object sender, TextChangedEventArgs e)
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

            AtualizarVencimentoPrevisto();
        }

        private void TxtPrazoDias_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                string limpo = new string(tb.Text.Where(char.IsDigit).ToArray());
                if (tb.Text != limpo)
                {
                    tb.Text = limpo;
                    tb.SelectionStart = limpo.Length;
                }
            }
            AtualizarVencimentoPrevisto();
        }

        private void AtualizarVencimentoPrevisto()
        {
            if (TxtVencimentoPrevisto == null)
                return;

            DateTime emissao = DateTime.TryParseExact(TxtDataEmissao.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dt)
                ? dt
                : DateTime.Today;

            int prazo = int.TryParse(TxtPrazoDias.Text.Trim(), out int dias) ? Math.Max(0, dias) : 0;
            DateTime venc = emissao.AddDays(prazo);

            TxtVencimentoPrevisto.Text = $"VENCIMENTO: {venc:dd/MM/yyyy} ({(prazo == 0 ? "A VISTA" : $"{prazo} DIAS")})";
        }

        private void TxtMoeda_GotFocus(object sender, RoutedEventArgs e)
        {
            FecharSugestoes();
            if (sender is TextBox tb)
            {
                tb.SelectionStart = tb.Text.Length;
                tb.SelectionLength = 0;
            }
        }

        private void TxtMoedaItem_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoMoeda || sender is not TextBox tb)
                return;

            _formatandoMoeda = true;
            try
            {
                string digitos = new string(tb.Text.Where(char.IsDigit).ToArray());
                if (digitos.Length > 12)
                    digitos = digitos.Substring(0, 12);

                decimal valor = 0m;
                if (long.TryParse(digitos, out long centavos))
                    valor = centavos / 100m;

                string formatado = valor.ToString("N2", _cultura);
                if (tb.Text != formatado)
                    tb.Text = formatado;

                tb.SelectionStart = tb.Text.Length;
            }
            finally
            {
                _formatandoMoeda = false;
            }

            RecalcularPreviewItem();
        }

        private void TxtItemQtd_TextChanged(object sender, TextChangedEventArgs e)
        {
            RecalcularPreviewItem();
        }

        // =====================================================================
        // DETALHE DOS PRODUTOS (INCLUSÃO / EDIÇÃO RÁPIDA / REMOÇÃO)
        // =====================================================================

        private void RecalcularPreviewItem()
        {
            if (TxtItemLiquidoPreview == null)
                return;

            decimal qtd = ParseDecimal(TxtItemQtd.Text, 1m);
            if (qtd <= 0m) qtd = 1m;

            decimal venda = ParseDecimal(TxtItemValorVenda.Text, 0m);
            decimal desc = ParseDecimal(TxtItemDesconto.Text, 0m);
            decimal acresc = ParseDecimal(TxtItemAcrescimo.Text, 0m);

            decimal liq = PedidoVendaService.CalcularLiquidoItem(venda, qtd, desc, acresc);
            TxtItemLiquidoPreview.Text = liq.ToString("C2", _cultura);
        }

        private void BtnAdicionarItem_Click(object sender, RoutedEventArgs e)
        {
            OcultarErro();
            FecharSugestoes();

            // Se o usuário digitou um código e clicou direto em Adicionar sem escolher na lista
            if (_produtoSelecionado == null && !string.IsNullOrWhiteSpace(TxtBuscaProduto.Text))
            {
                var encontrados = FiltrarProdutosLike(TxtBuscaProduto.Text);
                if (encontrados.Count == 1)
                {
                    _produtoSelecionado = encontrados[0];
                }
            }

            if (_produtoSelecionado == null)
            {
                MostrarErro("Busque e selecione um produto antes de clicar em Adicionar.");
                TxtBuscaProduto.Focus(FocusState.Programmatic);
                return;
            }

            decimal qtd = ParseDecimal(TxtItemQtd.Text, 1m);
            if (qtd <= 0m)
            {
                MostrarErro("Informe uma quantidade maior que zero.");
                return;
            }

            decimal valorVenda = ParseDecimal(TxtItemValorVenda.Text, 0m);
            decimal descontos = ParseDecimal(TxtItemDesconto.Text, 0m);
            decimal acrescimos = ParseDecimal(TxtItemAcrescimo.Text, 0m);
            decimal valorLiquido = PedidoVendaService.CalcularLiquidoItem(valorVenda, qtd, descontos, acrescimos);

            var novoItem = new PedidoVendaItem
            {
                PedidoVendaItemUuid = Guid.NewGuid().ToString(),
                PedidoVendaUuid = _pedidoVendaUuid,
                UsuarioUuid = _usuarioUuid,
                ProdutoUuid = _produtoSelecionado.ProdutoUuid,
                Produto = _produtoSelecionado,
                Quantidade = Math.Round(qtd, 3, MidpointRounding.AwayFromZero),
                ValorVenda = Math.Round(valorVenda, 2, MidpointRounding.AwayFromZero),
                Descontos = Math.Round(descontos, 2, MidpointRounding.AwayFromZero),
                Acrescimos = Math.Round(acrescimos, 2, MidpointRounding.AwayFromZero),
                ValorLiquido = valorLiquido,
                DataCadastro = DateTime.Today
            };

            _itens.Add(novoItem);
            LimparCamposItem();
            AtualizarRodapeTotais();
            TxtBuscaProduto.Focus(FocusState.Programmatic);
        }

        private void BtnRemoverItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is PedidoVendaItem item)
            {
                _itens.Remove(item);
                AtualizarRodapeTotais();
            }
        }

        private void ListaItens_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (ListaItens.SelectedItem is not PedidoVendaItem item)
                return;

            var prod = item.Produto ?? _produtosCatalogo.FirstOrDefault(p =>
                string.Equals(p.ProdutoUuid, item.ProdutoUuid, StringComparison.OrdinalIgnoreCase));

            if (prod != null)
            {
                AplicarProdutoSelecionado(prod, preencherValorPadrao: false);
            }

            _formatandoMoeda = true;
            try
            {
                TxtItemQtd.Text = item.Quantidade.ToString("0.###", _cultura);
                TxtItemValorVenda.Text = item.ValorVenda.ToString("N2", _cultura);
                TxtItemDesconto.Text = item.Descontos.ToString("N2", _cultura);
                TxtItemAcrescimo.Text = item.Acrescimos.ToString("N2", _cultura);
            }
            finally
            {
                _formatandoMoeda = false;
            }

            _itens.Remove(item);
            RecalcularPreviewItem();
            AtualizarRodapeTotais();
        }

        private void LimparCamposItem()
        {
            _produtoSelecionado = null;

            _atualizandoTextoBusca = true;
            try
            {
                TxtBuscaProduto.Text = string.Empty;
            }
            finally
            {
                _atualizandoTextoBusca = false;
            }

            _formatandoMoeda = true;
            try
            {
                TxtItemQtd.Text = "1";
                TxtItemValorVenda.Text = "0,00";
                TxtItemDesconto.Text = "0,00";
                TxtItemAcrescimo.Text = "0,00";
            }
            finally
            {
                _formatandoMoeda = false;
            }
            RecalcularPreviewItem();
        }

        private void AtualizarRodapeTotais()
        {
            var temp = new PedidoVenda();
            PedidoVendaService.RecalcularTotaisPedido(temp, _itens);

            TxtTotalVenda.Text = temp.TotalVenda.ToString("C2", _cultura);
            TxtTotalDescontos.Text = temp.TotalDescontos.ToString("C2", _cultura);
            TxtTotalAcrescimos.Text = temp.TotalAcrescimos.ToString("C2", _cultura);
            TxtValorLiquido.Text = temp.ValorLiquido.ToString("C2", _cultura);
        }

        // =====================================================================
        // SALVAR PEDIDO + ENVIAR PARA CONTAS A RECEBER
        // =====================================================================

        private void BtnSalvar_Click(object sender, RoutedEventArgs e)
        {
            OcultarErro();
            FecharSugestoes();

            try
            {
                if (!DateTime.TryParseExact(TxtDataEmissao.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dataEmissao))
                    throw new InvalidOperationException("Informe uma Data de Emissão válida (dd/mm/aaaa).");

                int prazoDias = int.TryParse(TxtPrazoDias.Text.Trim(), out int dias) ? dias : 0;

                string? entidadeUuid = (CboEntidade.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string? intermediarioUuid = (CboIntermediario.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string? categoriaUuid = (CboCategoriaReceita.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                string? contaUuid = (CboContaCorrente.SelectedItem as ComboBoxItem)?.Tag?.ToString();

                var cabecalho = new PedidoVenda
                {
                    PedidoVendaUuid = _pedidoVendaUuid,
                    UsuarioUuid = _usuarioUuid,
                    NrPedidoExterno = TxtNrPedidoExterno.Text.Trim(),
                    DataEmissao = dataEmissao,
                    EntidadeUuid = string.IsNullOrWhiteSpace(entidadeUuid) ? null : entidadeUuid,
                    IntermediarioUuid = string.IsNullOrWhiteSpace(intermediarioUuid) ? null : intermediarioUuid,
                    Descricao = TxtDescricao.Text.Trim(),
                    PrazoPagamentoDias = prazoDias,
                    CategoriaUuid = string.IsNullOrWhiteSpace(categoriaUuid) ? null : categoriaUuid,
                    ContaUuid = string.IsNullOrWhiteSpace(contaUuid) ? null : contaUuid
                };

                PedidoVendaService.SalvarPedidoVenda(cabecalho, _itens.ToList(), _ehEdicao);
                SalvoComSucesso = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MostrarErro(ex.Message);
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => this.Close();

        private decimal ParseDecimal(string texto, decimal padrao)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return padrao;

            string limpo = texto.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (decimal.TryParse(limpo, NumberStyles.Any, _cultura, out decimal v))
                return v;
            if (decimal.TryParse(limpo, NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                return v;

            return padrao;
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
    }
}