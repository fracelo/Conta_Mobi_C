using ContaMobi.Data;
using ContaMobi.Helpers;
using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Windows.Graphics;
using Windows.UI;

namespace ContaMobi.Views
{
    public sealed partial class LancamentoCartaoEditWindow : Window
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private readonly string? _cartaoPreSelecionadoUuid;
        private readonly LancamentoCartaoEdicaoDados? _dadosEdicao;
        private readonly bool _ehEdicao;

        private List<CartaoCredito> _cartoes = new();
        private List<Categoria> _categoriasDisponiveis = new();
        private List<Entidade> _todasEntidades = new();
        private Entidade? _entidadeSelecionada = null;

        private decimal _valorTotalDigitado = 0m;
        private int _nrParcelasDigitado = 1;
        private bool _carregandoTela = true;
        private bool _formatandoTexto = false;
        private bool _retornandoDeModal = false;

        public LancamentoCartaoEditWindow(string? cartaoPreSelecionadoUuid = null, string? lancamentoEditarUuid = null)
        {
            this.InitializeComponent();
            UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(820, 740));

            _cartaoPreSelecionadoUuid = cartaoPreSelecionadoUuid;

            if (!string.IsNullOrWhiteSpace(lancamentoEditarUuid))
            {
                _dadosEdicao = CartaoCreditoMovimentoService.ObterDadosEdicaoPorLancamento(lancamentoEditarUuid);
                _ehEdicao = true;
                this.Title = "CONTA MOBI // EDITAR LANCAMENTO NO CARTAO";
                TxtTituloModal.Text = _dadosEdicao.NrParcelas > 1
                    ? $"[ EDITANDO COMPRA PARCELADA ({_dadosEdicao.NrParcelas}x) // {_dadosEdicao.Descricao.ToUpperInvariant()} ]"
                    : $"[ EDITANDO LANCAMENTO // {_dadosEdicao.Descricao.ToUpperInvariant()} ]";
                BtnSalvar.Content = "[F10] SALVAR ALTERACOES DO LANCAMENTO";
            }
            else
            {
                _ehEdicao = false;
                TxtTituloModal.Text = "[ INCLUIR LANCAMENTO NO CARTAO DE CREDITO ]";
                BtnSalvar.Content = "[F10] CONFIRMAR LANCAMENTO NO CARTAO";
            }

            DtCompra.Date = _ehEdicao && _dadosEdicao != null
                ? new DateTimeOffset(_dadosEdicao.DataLancamento.Date)
                : DateTimeOffset.Now;

            CarregarDadosAuxiliares();
            PreencherCamposEdicao();

            _carregandoTela = false;
            AtualizarPrevias();
        }

        private void CarregarDadosAuxiliares()
        {
            // Em modo edição, inclui o cartão original mesmo que esteja inativo
            var ativos = CartaoCreditoMovimentoService.ListarCartoesAtivos();
            if (_ehEdicao && _dadosEdicao != null && !ativos.Any(c => c.CartaoUuid == _dadosEdicao.CartaoUuid))
            {
                var todos = CartaoCreditoMovimentoService.ListarTodosCartoes();
                var original = todos.FirstOrDefault(c => c.CartaoUuid == _dadosEdicao.CartaoUuid);
                if (original != null)
                    ativos.Insert(0, original);
            }

            _cartoes = ativos;
            CboCartao.Items.Clear();

            string? alvoCartaoUuid = _ehEdicao && _dadosEdicao != null
                ? _dadosEdicao.CartaoUuid
                : _cartaoPreSelecionadoUuid;

            ComboBoxItem? cartaoSel = null;
            foreach (var c in _cartoes)
            {
                string sufixoInativo = c.Ativo ? string.Empty : " [INATIVO]";
                var item = new ComboBoxItem
                {
                    Content = $"{c.NomeExibicao}{sufixoInativo}  |  Disp.: {c.LimiteAtualFormatado}  ({c.CicloFormatado})",
                    Tag = c.CartaoUuid
                };
                CboCartao.Items.Add(item);

                if (!string.IsNullOrWhiteSpace(alvoCartaoUuid) &&
                    string.Equals(c.CartaoUuid, alvoCartaoUuid, StringComparison.OrdinalIgnoreCase))
                {
                    cartaoSel = item;
                }
            }

            if (cartaoSel != null)
                CboCartao.SelectedItem = cartaoSel;
            else if (CboCartao.Items.Count > 0)
                CboCartao.SelectedIndex = 0;

            RecarregarCategoriasCombo(_ehEdicao ? _dadosEdicao?.CategoriaUuid : null);
            RecarregarEntidadesDoBanco();
        }

        private void RecarregarEntidadesDoBanco()
        {
            using var db = new AppDbContext();
            _todasEntidades = db.Entidades
                .AsNoTracking()
                .OrderBy(e => e.NomeRazao)
                .ToList();
        }

        private void RecarregarCategoriasCombo(string? categoriaUuidParaSelecionar = null)
        {
            CboCategoria.ItemsSource = null;
            CboCategoria.Items.Clear();
            CboCategoria.Items.Add(new ComboBoxItem
            {
                Content = "[ SELECIONE UMA CATEGORIA ]",
                Tag = null
            });

            try
            {
                using var db = new AppDbContext();

                var todasCategorias = db.Categorias
                    .AsNoTracking()
                    .Where(c => c.CategoriaUuid != TransferenciaService.CategoriaTransferenciaUuid)
                    .OrderBy(c => c.Descricao)
                    .ToList();

                static bool EhDespesa(Categoria c)
                {
                    string t = (c.Tipo ?? string.Empty).Trim().ToUpperInvariant();
                    return t == "D" || t == "P" || t.StartsWith("DES") || t.StartsWith("DEB") || t == "S";
                }

                _categoriasDisponiveis = todasCategorias
                    .Where(c => EhDespesa(c) && c.Nivel >= 2 && c.AceitaLancamento)
                    .OrderBy(c => c.Descricao)
                    .ToList();

                var mapaTodas = todasCategorias
                    .GroupBy(c => c.CategoriaUuid.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                var filhosPorPai = _categoriasDisponiveis
                    .Where(c => !string.IsNullOrWhiteSpace(c.PaiUuid))
                    .GroupBy(c => c.PaiUuid!.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.OrderBy(f => f.Descricao).ToList(), StringComparer.OrdinalIgnoreCase);

                var paisOrdenados = filhosPorPai.Keys
                    .Where(paiId => mapaTodas.ContainsKey(paiId))
                    .Select(paiId => mapaTodas[paiId])
                    .OrderBy(p => p.Descricao)
                    .ToList();

                ComboBoxItem? itemParaSelecionar = null;
                var adicionados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var pai in paisOrdenados)
                {
                    string paiId = pai.CategoriaUuid.Trim();
                    if (!filhosPorPai.TryGetValue(paiId, out var filhas) || filhas.Count == 0)
                        continue;

                    CboCategoria.Items.Add(new ComboBoxItem
                    {
                        Content = pai.Descricao.ToUpperInvariant(),
                        Tag = null,
                        IsEnabled = false,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromArgb(255, 130, 145, 160))
                    });

                    foreach (var filha in filhas)
                    {
                        var itemFilha = new ComboBoxItem
                        {
                            Content = $"   └─ {filha.Descricao}",
                            Tag = filha
                        };
                        CboCategoria.Items.Add(itemFilha);
                        adicionados.Add(filha.CategoriaUuid.Trim());

                        if (!string.IsNullOrWhiteSpace(categoriaUuidParaSelecionar) &&
                            string.Equals(filha.CategoriaUuid.Trim(), categoriaUuidParaSelecionar.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            itemParaSelecionar = itemFilha;
                        }
                    }
                }

                foreach (var solta in _categoriasDisponiveis.Where(c => !adicionados.Contains(c.CategoriaUuid.Trim())))
                {
                    var itemSolto = new ComboBoxItem
                    {
                        Content = $"   └─ {solta.Descricao}",
                        Tag = solta
                    };
                    CboCategoria.Items.Add(itemSolto);

                    if (!string.IsNullOrWhiteSpace(categoriaUuidParaSelecionar) &&
                        string.Equals(solta.CategoriaUuid.Trim(), categoriaUuidParaSelecionar.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        itemParaSelecionar = itemSolto;
                    }
                }

                if (itemParaSelecionar != null)
                    CboCategoria.SelectedItem = itemParaSelecionar;
                else
                    CboCategoria.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar Categorias: {ex.Message}");
            }
        }

        private void PreencherCamposEdicao()
        {
            if (!_ehEdicao || _dadosEdicao == null)
                return;

            _formatandoTexto = true;

            TxtDescricao.Text = _dadosEdicao.Descricao;
            TxtObservacao.Text = _dadosEdicao.Observacao ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(_dadosEdicao.EntidadeUuid))
            {
                _entidadeSelecionada = _todasEntidades.FirstOrDefault(e => e.EntidadeUuid == _dadosEdicao.EntidadeUuid);
                AsbEntidade.Text = _entidadeSelecionada?.NomeRazao ?? string.Empty;
            }
            else
            {
                _entidadeSelecionada = null;
                AsbEntidade.Text = string.Empty;
            }

            _valorTotalDigitado = Math.Max(0m, _dadosEdicao.ValorTotal);
            TxtValorTotal.Text = _valorTotalDigitado > 0m
                ? _valorTotalDigitado.ToString("N2", _cultura)
                : string.Empty;

            _nrParcelasDigitado = Math.Clamp(_dadosEdicao.NrParcelas, 1, 60);
            TxtNrParcelas.Text = _nrParcelasDigitado.ToString();

            if (!_dadosEdicao.PodeEditar)
            {
                BtnSalvar.IsEnabled = false;
                ExibirMensagem("> [AVISO] Este lancamento possui fatura ja paga ou parcial e nao pode ser alterado.", true);
            }

            _formatandoTexto = false;
        }

        #region Botões [+] ADD (Categoria e Entidade em Modo Modal)

        private void BtnAddCategoria_Click(object sender, RoutedEventArgs e)
        {
            HashSet<string> idsTodasAntes;
            Categoria? grupoPaiPadrao;

            using (var db = new AppDbContext())
            {
                idsTodasAntes = db.Categorias
                    .AsNoTracking()
                    .Select(c => c.CategoriaUuid)
                    .ToHashSet();

                grupoPaiPadrao = db.Categorias
                    .AsNoTracking()
                    .FirstOrDefault(c => c.Tipo == "D" && c.Nivel == 1);
            }

            var novaCategoria = new Categoria
            {
                CategoriaUuid = Guid.NewGuid().ToString(),
                Tipo = "D",
                Nivel = grupoPaiPadrao != null ? (short)2 : (short)1,
                PaiUuid = grupoPaiPadrao?.CategoriaUuid,
                AceitaLancamento = true
            };

            var editorCategoria = new CategoriaEditWindow(novaCategoria);
            UIThemeHelper.AbrirModal(editorCategoria, this);

            editorCategoria.Closed += (s, ev) =>
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        _retornandoDeModal = true;

                        using var db = new AppDbContext();
                        var novasSubcategorias = db.Categorias
                            .AsNoTracking()
                            .Where(c => c.Tipo == "D"
                                     && c.Nivel >= 2
                                     && c.AceitaLancamento
                                     && c.CategoriaUuid != TransferenciaService.CategoriaTransferenciaUuid
                                     && !idsTodasAntes.Contains(c.CategoriaUuid))
                            .OrderByDescending(c => c.CriadoEm)
                            .ToList();

                        var recemCriada = novasSubcategorias.FirstOrDefault();

                        if (recemCriada != null)
                        {
                            RecarregarCategoriasCombo(recemCriada.CategoriaUuid);
                            TxtDescricao.Focus(FocusState.Programmatic);
                        }
                        else
                        {
                            string? atualUuid = ((CboCategoria.SelectedItem as ComboBoxItem)?.Tag as Categoria)?.CategoriaUuid;
                            RecarregarCategoriasCombo(atualUuid);
                        }
                    }
                    finally
                    {
                        _retornandoDeModal = false;
                    }
                });
            };
        }

        private void AsbEntidade_GotFocus(object sender, RoutedEventArgs e)
        {
            if (_retornandoDeModal) return;
            FiltrarSugestoesEntidade(AsbEntidade.Text);
            AsbEntidade.IsSuggestionListOpen = true;
        }

        private void AsbEntidade_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                _entidadeSelecionada = null;
                FiltrarSugestoesEntidade(sender.Text);
            }
        }

        private void FiltrarSugestoesEntidade(string? texto)
        {
            string termo = (texto ?? string.Empty).Trim().ToLowerInvariant();
            var filtradas = string.IsNullOrEmpty(termo)
                ? _todasEntidades
                : _todasEntidades.Where(e =>
                    e.NomeRazao.ToLowerInvariant().Contains(termo) ||
                    (!string.IsNullOrEmpty(e.CpfCnpj) && e.CpfCnpj.Contains(termo))).ToList();

            AsbEntidade.DisplayMemberPath = "NomeRazao";
            AsbEntidade.TextMemberPath = "NomeRazao";
            AsbEntidade.ItemsSource = filtradas;
        }

        private void AsbEntidade_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is Entidade ent)
            {
                _entidadeSelecionada = ent;
                sender.Text = ent.NomeRazao;
            }
        }

        private void BtnAddEntidade_Click(object sender, RoutedEventArgs e)
        {
            var idsExistentes = _todasEntidades.Select(x => x.EntidadeUuid).ToHashSet();

            var novaEntidade = new Entidade
            {
                EntidadeUuid = Guid.NewGuid().ToString(),
                TipoEntidade = "Fornecedor",
                TipoPessoa = "F",
                NomeRazao = AsbEntidade.Text?.Trim() ?? string.Empty
            };

            var editorEntidade = new EntidadeEditWindow(novaEntidade);
            UIThemeHelper.AbrirModal(editorEntidade, this);

            editorEntidade.Closed += (s, ev) =>
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        _retornandoDeModal = true;
                        RecarregarEntidadesDoBanco();
                        FiltrarSugestoesEntidade(string.Empty);

                        var recemCriada = _todasEntidades.FirstOrDefault(x => !idsExistentes.Contains(x.EntidadeUuid));
                        if (recemCriada != null)
                        {
                            _entidadeSelecionada = recemCriada;
                            AsbEntidade.Text = recemCriada.NomeRazao;
                            TxtValorTotal.Focus(FocusState.Programmatic);
                        }
                    }
                    finally
                    {
                        _retornandoDeModal = false;
                    }
                });
            };
        }

        #endregion

        private CartaoCredito? ObterCartaoSelecionado()
        {
            string? cartaoUuid = (CboCartao.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (string.IsNullOrWhiteSpace(cartaoUuid))
                return null;

            return _cartoes.FirstOrDefault(c => c.CartaoUuid == cartaoUuid);
        }

        private void CboCartao_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_carregandoTela) return;
            AtualizarPrevias();
        }

        private void DtCompra_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
        {
            if (_carregandoTela) return;
            AtualizarPrevias();
        }

        private void TxtValorTotal_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto) return;

            _formatandoTexto = true;
            string digitos = new string(TxtValorTotal.Text.Where(char.IsDigit).ToArray());

            if (!string.IsNullOrEmpty(digitos) && decimal.TryParse(digitos, out decimal centavos))
            {
                _valorTotalDigitado = centavos / 100m;
                TxtValorTotal.Text = _valorTotalDigitado.ToString("N2", _cultura);
                TxtValorTotal.SelectionStart = TxtValorTotal.Text.Length;
            }
            else
            {
                _valorTotalDigitado = 0m;
                TxtValorTotal.Text = string.Empty;
            }
            _formatandoTexto = false;

            AtualizarPrevias();
        }

        private void TxtNrParcelas_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto) return;

            _formatandoTexto = true;
            string digitos = new string(TxtNrParcelas.Text.Where(char.IsDigit).ToArray());
            if (TxtNrParcelas.Text != digitos)
            {
                TxtNrParcelas.Text = digitos;
                TxtNrParcelas.SelectionStart = digitos.Length;
            }

            _nrParcelasDigitado = int.TryParse(digitos, out int n) && n > 0 ? Math.Min(n, 60) : 1;
            _formatandoTexto = false;

            AtualizarPrevias();
        }

        private void AtualizarPrevias()
        {
            if (TxtValorParcelaPreview == null || TxtFaturaDestinoPreview == null ||
                TxtLimiteAtualInfo == null || TxtNovoLimitePreview == null)
                return;

            int parcelas = Math.Max(1, _nrParcelasDigitado);
            decimal valorParcela = _valorTotalDigitado > 0m
                ? Math.Round(_valorTotalDigitado / parcelas, 2, MidpointRounding.AwayFromZero)
                : 0m;

            TxtValorParcelaPreview.Text = $"{parcelas}x de {valorParcela.ToString("C2", _cultura)}";

            var cartao = ObterCartaoSelecionado();
            if (cartao == null)
            {
                TxtFaturaDestinoPreview.Text = "Selecione um cartao.";
                TxtLimiteAtualInfo.Text = "Limite disponivel atual: R$ 0,00";
                TxtNovoLimitePreview.Text = "Limite apos compra: R$ 0,00";
                return;
            }

            DateTime dataCompra = DtCompra.Date.HasValue ? DtCompra.Date.Value.DateTime.Date : DateTime.Today;

            try
            {
                var previa = CartaoCreditoMovimentoService.SimularPrimeiraFaturaDestino(cartao.CartaoUuid, dataCompra);
                string sufixoParcelas = parcelas > 1 ? $" (+ {parcelas - 1} faturas seguintes)" : string.Empty;
                TxtFaturaDestinoPreview.Text = $"{previa.DescricaoFormatada}{sufixoParcelas}";
            }
            catch
            {
                TxtFaturaDestinoPreview.Text = "-";
            }

            decimal limiteBase = cartao.LimiteAtual;
            if (_ehEdicao && _dadosEdicao != null &&
                string.Equals(cartao.CartaoUuid, _dadosEdicao.CartaoUuid, StringComparison.OrdinalIgnoreCase))
            {
                limiteBase = Math.Min(cartao.LimiteTotal, limiteBase + _dadosEdicao.ValorTotal);
            }

            decimal novoLimite = limiteBase - _valorTotalDigitado;
            TxtLimiteAtualInfo.Text = _ehEdicao
                ? $"Limite disponivel (c/ estorno original): {limiteBase.ToString("C2", _cultura)}"
                : $"Limite disponivel atual: {limiteBase.ToString("C2", _cultura)}";

            TxtNovoLimitePreview.Text = novoLimite >= 0m
                ? $"Limite apos salvar: {novoLimite.ToString("C2", _cultura)}"
                : $"ATENCAO - EXCEDE LIMITE EM: {Math.Abs(novoLimite).ToString("C2", _cultura)}";

            TxtNovoLimitePreview.Foreground = novoLimite >= 0m
                ? new SolidColorBrush(Color.FromArgb(255, 0, 255, 102))
                : new SolidColorBrush(Color.FromArgb(255, 255, 85, 85));
        }

        private void BtnSalvar_Click(object sender, RoutedEventArgs e)
        {
            TxtMensagem.Visibility = Visibility.Collapsed;

            var cartao = ObterCartaoSelecionado();
            if (cartao == null)
            {
                ExibirMensagem("> [ERRO] Selecione um cartao de credito.", true);
                CboCartao.Focus(FocusState.Programmatic);
                return;
            }

            if (!DtCompra.Date.HasValue)
            {
                ExibirMensagem("> [ERRO] Informe a data da compra.", true);
                DtCompra.Focus(FocusState.Programmatic);
                return;
            }

            Categoria? categoriaSelecionada = (CboCategoria.SelectedItem as ComboBoxItem)?.Tag as Categoria
                                           ?? CboCategoria.SelectedItem as Categoria;

            if (categoriaSelecionada == null)
            {
                ExibirMensagem("> [ERRO] Selecione uma categoria de despesa valida no combo.", true);
                CboCategoria.Focus(FocusState.Programmatic);
                return;
            }

            string descricao = TxtDescricao.Text.Trim();
            if (string.IsNullOrEmpty(descricao))
            {
                ExibirMensagem("> [ERRO] Informe a descricao da compra.", true);
                TxtDescricao.Focus(FocusState.Programmatic);
                return;
            }

            if (_valorTotalDigitado <= 0m)
            {
                ExibirMensagem("> [ERRO] Informe um valor total maior que zero.", true);
                TxtValorTotal.Focus(FocusState.Programmatic);
                return;
            }

            if (!int.TryParse(TxtNrParcelas.Text.Trim(), out int nrParcelas) || nrParcelas < 1 || nrParcelas > 60)
            {
                ExibirMensagem("> [ERRO] Informe o numero de parcelas entre 1 e 60.", true);
                TxtNrParcelas.Focus(FocusState.Programmatic);
                return;
            }

            if (_entidadeSelecionada == null && !string.IsNullOrWhiteSpace(AsbEntidade.Text))
            {
                _entidadeSelecionada = _todasEntidades.FirstOrDefault(ent =>
                    ent.NomeRazao.Equals(AsbEntidade.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            string usuarioUuid = App.SupabaseClient?.Auth.CurrentUser?.Id ?? cartao.UsuarioUuid;

            try
            {
                if (_ehEdicao && _dadosEdicao != null)
                {
                    CartaoCreditoMovimentoService.AtualizarCompraCartao(
                        grupoParcelamentoUuid: _dadosEdicao.GrupoParcelamentoUuid,
                        usuarioUuid: usuarioUuid,
                        cartaoUuid: cartao.CartaoUuid,
                        categoriaUuid: categoriaSelecionada.CategoriaUuid,
                        entidadeUuid: _entidadeSelecionada?.EntidadeUuid,
                        dataLancamento: DtCompra.Date.Value.DateTime.Date,
                        descricao: descricao,
                        valorTotal: _valorTotalDigitado,
                        nrParcelas: nrParcelas,
                        observacao: TxtObservacao.Text);
                }
                else
                {
                    CartaoCreditoMovimentoService.SalvarCompraCartao(
                        usuarioUuid: usuarioUuid,
                        cartaoUuid: cartao.CartaoUuid,
                        categoriaUuid: categoriaSelecionada.CategoriaUuid,
                        entidadeUuid: _entidadeSelecionada?.EntidadeUuid,
                        dataLancamento: DtCompra.Date.Value.DateTime.Date,
                        descricao: descricao,
                        valorTotal: _valorTotalDigitado,
                        nrParcelas: nrParcelas,
                        observacao: TxtObservacao.Text);
                }

                this.Close();
            }
            catch (Exception ex)
            {
                ExibirMensagem($"> [ERRO AO SALVAR LANCAMENTO]: {ex.Message}", true);
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => this.Close();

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