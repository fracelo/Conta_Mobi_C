using ContaMobi.Data;
using ContaMobi.Helpers;
using ContaMobi.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Globalization;
using System.Linq;
using Windows.Graphics;
using Windows.UI;

namespace ContaMobi.Views
{
    public sealed partial class FaturaPagamentoWindow : Window
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private readonly string _faturaUuid;
        private FaturaCartao? _fatura;
        private CartaoCredito? _cartao;

        private decimal _valorPagoAgora = 0m;
        private decimal _saldoRestante = 0m;
        private decimal _valorTotalRolar = 0m;
        private int _qtdParcelas = 3;
        private decimal _valorCadaParcela = 0m;

        private bool _carregandoTela = true;
        private bool _formatandoTexto = false;

        public FaturaPagamentoWindow(string faturaUuid)
        {
            this.InitializeComponent();
            UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(840, 760));

            _faturaUuid = faturaUuid;
            DtPagamento.Date = DateTimeOffset.Now;

            CarregarDados();
            _carregandoTela = false;
            AplicarVisibilidadePorModo(recalcularSugestoes: true);
        }

        private void CarregarDados()
        {
            _fatura = CartaoCreditoFaturaService.ObterFaturaComCartao(_faturaUuid);
            if (_fatura == null || _fatura.CartaoCredito == null)
            {
                ExibirMensagem("> [ERRO] Fatura ou cartao nao encontrado.", true);
                BtnConfirmar.IsEnabled = false;
                return;
            }

            _cartao = _fatura.CartaoCredito;

            string comp = CartaoCreditoFaturaService.FormatarCompetenciaMMYYYY(_fatura.MesAnoFatura);
            TxtTitulo.Text = $"[ PAGAR FATURA {comp} // {_cartao.NomeExibicao.ToUpperInvariant()} ]";
            TxtInfoCartao.Text = $"Total Fatura: {_fatura.TotalFatura.ToString("C2", _cultura)}  |  Ja Pago: {_fatura.TotalPago.ToString("C2", _cultura)}  |  Limite Disp.: {_cartao.LimiteAtualFormatado}";

            TxtSaldoFaturaAtual.Text = _fatura.SaldoFatura.ToString("C2", _cultura);
            TxtTaxaCartaoInfo.Text = $"{_cartao.TaxaMensalEfetivaPercentual.ToString("N2", _cultura)}% a.m. ({_cartao.JurosRotativoFormatado})";
            TxtVencStatusInfo.Text = $"{_fatura.VencimentoFatura:dd/MM/yyyy} • {_fatura.StatusFatura}";

            // Carrega contas correntes e pré-seleciona a conta padrão do cartão
            var contas = CartaoCreditoCadastroService.ListarContasCorrentes();
            CboContaCorrente.Items.Clear();
            CboContaCorrente.Items.Add(new ComboBoxItem
            {
                Content = "[ NAO LANCAR EM CONTA CORRENTE ]",
                Tag = string.Empty
            });

            ComboBoxItem? contaSel = CboContaCorrente.Items[0] as ComboBoxItem;
            foreach (var c in contas)
            {
                string texto = string.IsNullOrWhiteSpace(c.BancoFormatado)
                    ? c.Descricao
                    : $"{c.Descricao} ({c.BancoFormatado})";

                var item = new ComboBoxItem { Content = texto, Tag = c.ContaUuid };
                CboContaCorrente.Items.Add(item);

                if (!string.IsNullOrWhiteSpace(_cartao.ContaUuid) &&
                    string.Equals(c.ContaUuid, _cartao.ContaUuid, StringComparison.OrdinalIgnoreCase))
                {
                    contaSel = item;
                }
            }

            if (contaSel == CboContaCorrente.Items[0] && CboContaCorrente.Items.Count > 1)
                contaSel = CboContaCorrente.Items[1] as ComboBoxItem;

            CboContaCorrente.SelectedItem = contaSel;

            _valorPagoAgora = _fatura.SaldoFatura;
            _saldoRestante = 0m;
            DefinirTextoMoeda(TxtValorPagoAgora, _valorPagoAgora);
            DefinirTextoMoeda(TxtSaldoRestante, _saldoRestante);
        }

        private string ObterTipoOperacaoTag() =>
            (CboTipoOperacao?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "TOTAL";

        private string ObterDestinoSaldoTag() =>
            (CboDestinoSaldo?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ROLAR";

        private void CboTipoOperacao_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_carregandoTela) return;
            AplicarVisibilidadePorModo(recalcularSugestoes: true);
        }

        private void CboDestinoSaldo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_carregandoTela) return;
            AplicarVisibilidadePorModo(recalcularSugestoes: true);
        }

        private void AplicarVisibilidadePorModo(bool recalcularSugestoes)
        {
            if (_fatura == null || _cartao == null) return;

            string tipoOp = ObterTipoOperacaoTag();
            string destino = ObterDestinoSaldoTag();

            if (tipoOp == "TOTAL")
            {
                GridContaEData.Visibility = Visibility.Visible;
                TxtValorPagoAgora.IsEnabled = false;
                TxtSaldoRestante.IsEnabled = false;
                PainelDestinoSaldo.Visibility = Visibility.Collapsed;
                PainelRolagem.Visibility = Visibility.Collapsed;
                PainelParcelamento.Visibility = Visibility.Collapsed;

                if (recalcularSugestoes)
                {
                    _valorPagoAgora = _fatura.SaldoFatura;
                    _saldoRestante = 0m;
                    DefinirTextoMoeda(TxtValorPagoAgora, _valorPagoAgora);
                    DefinirTextoMoeda(TxtSaldoRestante, 0m);
                }
            }
            else if (tipoOp == "PARCELAMENTO_TOTAL")
            {
                GridContaEData.Visibility = Visibility.Collapsed;
                TxtValorPagoAgora.IsEnabled = false;
                TxtSaldoRestante.IsEnabled = true;
                PainelDestinoSaldo.Visibility = Visibility.Collapsed;
                PainelRolagem.Visibility = Visibility.Collapsed;
                PainelParcelamento.Visibility = Visibility.Visible;

                if (recalcularSugestoes)
                {
                    _valorPagoAgora = 0m;
                    _saldoRestante = _fatura.SaldoFatura;
                    DefinirTextoMoeda(TxtValorPagoAgora, 0m);
                    DefinirTextoMoeda(TxtSaldoRestante, _saldoRestante);
                    RecalcularSugestaoParcelamento();
                }
            }
            else // PARCIAL
            {
                GridContaEData.Visibility = Visibility.Visible;
                TxtValorPagoAgora.IsEnabled = true;
                TxtSaldoRestante.IsEnabled = true;
                PainelDestinoSaldo.Visibility = Visibility.Visible;

                PainelRolagem.Visibility = destino == "ROLAR" ? Visibility.Visible : Visibility.Collapsed;
                PainelParcelamento.Visibility = destino == "PARCELAR" ? Visibility.Visible : Visibility.Collapsed;

                if (recalcularSugestoes)
                {
                    if (_valorPagoAgora <= 0m || _valorPagoAgora >= _fatura.SaldoFatura)
                    {
                        _valorPagoAgora = Math.Round(_fatura.SaldoFatura / 2m, 2, MidpointRounding.AwayFromZero);
                        DefinirTextoMoeda(TxtValorPagoAgora, _valorPagoAgora);
                    }

                    _saldoRestante = Math.Max(0m, _fatura.SaldoFatura - _valorPagoAgora);
                    DefinirTextoMoeda(TxtSaldoRestante, _saldoRestante);

                    RecalcularSugestaoRolagem();
                    RecalcularSugestaoParcelamento();
                }
            }

            AtualizarResumoFinal();
        }

        private void TxtValorPagoAgora_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto || _fatura == null) return;

            _valorPagoAgora = FormatarEntradaMoeda(TxtValorPagoAgora);

            if (ObterTipoOperacaoTag() == "PARCIAL")
            {
                _saldoRestante = Math.Max(0m, _fatura.SaldoFatura - _valorPagoAgora);
                DefinirTextoMoeda(TxtSaldoRestante, _saldoRestante);
                RecalcularSugestaoRolagem();
                RecalcularSugestaoParcelamento();
            }

            AtualizarResumoFinal();
        }

        private void TxtSaldoRestante_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto) return;

            _saldoRestante = FormatarEntradaMoeda(TxtSaldoRestante);
            RecalcularSugestaoRolagem();
            RecalcularSugestaoParcelamento();
            AtualizarResumoFinal();
        }

        private void TxtValorTotalRolar_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto) return;

            _valorTotalRolar = FormatarEntradaMoeda(TxtValorTotalRolar);
            AtualizarInfoJurosRolagem();
            AtualizarResumoFinal();
        }

        private void TxtQtdParcelas_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto) return;

            _formatandoTexto = true;
            string digitos = new string(TxtQtdParcelas.Text.Where(char.IsDigit).ToArray());
            if (TxtQtdParcelas.Text != digitos)
            {
                TxtQtdParcelas.Text = digitos;
                TxtQtdParcelas.SelectionStart = digitos.Length;
            }
            _qtdParcelas = int.TryParse(digitos, out int n) && n >= 2 ? Math.Min(n, 48) : 2;
            _formatandoTexto = false;

            RecalcularSugestaoParcelamento();
            AtualizarResumoFinal();
        }

        private void TxtValorCadaParcela_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formatandoTexto) return;

            _valorCadaParcela = FormatarEntradaMoeda(TxtValorCadaParcela);
            AtualizarInfoParcelamento();
            AtualizarResumoFinal();
        }

        private void RecalcularSugestaoRolagem()
        {
            if (_cartao == null) return;

            _valorTotalRolar = CartaoCreditoFaturaService.CalcularSugestaoRolagemProximoMes(
                _saldoRestante,
                _cartao.TaxaMensalEfetivaDecimal);

            DefinirTextoMoeda(TxtValorTotalRolar, _valorTotalRolar);
            AtualizarInfoJurosRolagem();
        }

        private void AtualizarInfoJurosRolagem()
        {
            if (TxtJurosRolagemCalculado == null) return;

            decimal juros = Math.Max(0m, _valorTotalRolar - _saldoRestante);
            TxtJurosRolagemCalculado.Text = $"Juros embutidos: {juros.ToString("C2", _cultura)}";
        }

        private void RecalcularSugestaoParcelamento()
        {
            if (_cartao == null) return;

            int qtd = Math.Clamp(_qtdParcelas, 2, 48);
            _valorCadaParcela = CartaoCreditoFaturaService.CalcularSugestaoValorParcela(
                _saldoRestante,
                qtd,
                _cartao.TaxaMensalEfetivaDecimal);

            DefinirTextoMoeda(TxtValorCadaParcela, _valorCadaParcela);
            AtualizarInfoParcelamento();
        }

        private void AtualizarInfoParcelamento()
        {
            if (TxtTotalParceladoInfo == null || TxtJurosParcelamentoInfo == null) return;

            int qtd = Math.Clamp(_qtdParcelas, 2, 48);
            decimal total = _valorCadaParcela * qtd;
            decimal juros = Math.Max(0m, total - _saldoRestante);

            TxtTotalParceladoInfo.Text = $"Total parcelado ({qtd}x): {total.ToString("C2", _cultura)}";
            TxtJurosParcelamentoInfo.Text = $"Juros totais: {juros.ToString("C2", _cultura)}";
        }

        private void AtualizarResumoFinal()
        {
            if (TxtResumoOperacao == null || _fatura == null) return;

            string tipoOp = ObterTipoOperacaoTag();
            string destino = ObterDestinoSaldoTag();

            if (tipoOp == "TOTAL")
            {
                TxtResumoOperacao.Text = $"RESUMO: Quitar integralmente {_valorPagoAgora.ToString("C2", _cultura)} e devolver este valor ao limite disponivel do cartao.";
            }
            else if (tipoOp == "PARCELAMENTO_TOTAL")
            {
                int qtd = Math.Clamp(_qtdParcelas, 2, 48);
                decimal total = _valorCadaParcela * qtd;
                TxtResumoOperacao.Text = $"RESUMO: Encerrar fatura atual sem desembolso imediato e lancar {qtd}x de {_valorCadaParcela.ToString("C2", _cultura)} (total {total.ToString("C2", _cultura)}) nas proximas faturas.";
            }
            else if (destino == "MANTER")
            {
                TxtResumoOperacao.Text = $"RESUMO: Pagar {_valorPagoAgora.ToString("C2", _cultura)} agora e manter {_saldoRestante.ToString("C2", _cultura)} em aberto nesta mesma fatura (sem juros).";
            }
            else if (destino == "ROLAR")
            {
                decimal juros = Math.Max(0m, _valorTotalRolar - _saldoRestante);
                TxtResumoOperacao.Text = $"RESUMO: Pagar {_valorPagoAgora.ToString("C2", _cultura)} agora e rolar {_valorTotalRolar.ToString("C2", _cultura)} (juros {juros.ToString("C2", _cultura)}) para a proxima fatura.";
            }
            else
            {
                int qtd = Math.Clamp(_qtdParcelas, 2, 48);
                decimal total = _valorCadaParcela * qtd;
                TxtResumoOperacao.Text = $"RESUMO: Pagar {_valorPagoAgora.ToString("C2", _cultura)} agora e parcelar o saldo restante em {qtd}x de {_valorCadaParcela.ToString("C2", _cultura)} (total {total.ToString("C2", _cultura)}) nas proximas faturas.";
            }
        }

        private void BtnConfirmar_Click(object sender, RoutedEventArgs e)
        {
            TxtMensagem.Visibility = Visibility.Collapsed;

            if (_fatura == null || _cartao == null)
                return;

            string tipoOp = ObterTipoOperacaoTag();
            string destino = ObterDestinoSaldoTag();

            ModoPagamentoFatura modo = tipoOp switch
            {
                "TOTAL" => ModoPagamentoFatura.Total,
                "PARCELAMENTO_TOTAL" => ModoPagamentoFatura.ParcelamentoTotal,
                _ => destino switch
                {
                    "MANTER" => ModoPagamentoFatura.ParcialManterNaFatura,
                    "PARCELAR" => ModoPagamentoFatura.ParcialParcelarSaldo,
                    _ => ModoPagamentoFatura.ParcialRolarProximoMes
                }
            };

            string? contaUuid = (CboContaCorrente.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            DateTime dataPgto = DtPagamento.Date.HasValue ? DtPagamento.Date.Value.DateTime.Date : DateTime.Today;
            string usuarioUuid = App.SupabaseClient?.Auth.CurrentUser?.Id ?? _cartao.UsuarioUuid;

            try
            {
                CartaoCreditoFaturaService.RegistrarPagamentoFatura(new ParametrosPagamentoFatura
                {
                    FaturaUuid = _fatura.FaturaUuid,
                    UsuarioUuid = usuarioUuid,
                    ContaCorrenteUuid = string.IsNullOrWhiteSpace(contaUuid) ? null : contaUuid,
                    DataPagamento = dataPgto,
                    Modo = modo,
                    ValorPagoAgora = _valorPagoAgora,
                    SaldoRestanteInformado = _saldoRestante,
                    ValorTotalRolarProximoMes = _valorTotalRolar,
                    QuantidadeParcelas = Math.Clamp(_qtdParcelas, 2, 48),
                    ValorCadaParcela = _valorCadaParcela,
                    Observacao = TxtObservacao.Text
                });

                this.Close();
            }
            catch (Exception ex)
            {
                ExibirMensagem($"> [ERRO AO REGISTRAR PAGAMENTO]: {ex.Message}", true);
            }
        }

        private decimal FormatarEntradaMoeda(TextBox tb)
        {
            _formatandoTexto = true;
            string digitos = new string(tb.Text.Where(char.IsDigit).ToArray());
            decimal valor = 0m;

            if (!string.IsNullOrEmpty(digitos) && decimal.TryParse(digitos, out decimal centavos))
            {
                valor = centavos / 100m;
                tb.Text = valor.ToString("N2", _cultura);
                tb.SelectionStart = tb.Text.Length;
            }
            else
            {
                tb.Text = string.Empty;
            }

            _formatandoTexto = false;
            return valor;
        }

        private void DefinirTextoMoeda(TextBox tb, decimal valor)
        {
            _formatandoTexto = true;
            tb.Text = valor > 0m ? valor.ToString("N2", _cultura) : "0,00";
            _formatandoTexto = false;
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