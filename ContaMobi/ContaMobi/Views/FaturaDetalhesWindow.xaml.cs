using ContaMobi.Data;
using ContaMobi.Helpers;
using Microsoft.UI.Xaml;
using System.Globalization;
using Windows.Graphics;

namespace ContaMobi.Views
{
    public sealed partial class FaturaDetalhesWindow : Window
    {
        private readonly CultureInfo _cultura = new("pt-BR");

        public FaturaDetalhesWindow(string faturaUuid)
        {
            this.InitializeComponent();
            UIThemeHelper.AplicarBarraTituloRetro(this);
            this.AppWindow.Resize(new SizeInt32(840, 620));

            CarregarDetalhes(faturaUuid);
        }

        private void CarregarDetalhes(string faturaUuid)
        {
            var fatura = CartaoCreditoFaturaService.ObterFaturaComCartao(faturaUuid);
            if (fatura == null)
            {
                TxtTitulo.Text = "[ FATURA NAO ENCONTRADA ]";
                return;
            }

            string comp = CartaoCreditoFaturaService.FormatarCompetenciaMMYYYY(fatura.MesAnoFatura);
            string nomeCartao = fatura.CartaoCredito?.NomeExibicao ?? "CARTAO";

            TxtTitulo.Text = $"[ FATURA {comp} // {nomeCartao.ToUpperInvariant()} ]";
            TxtSubtitulo.Text = $"Fechamento: {fatura.DataFechamento:dd/MM/yyyy}  |  Vencimento: {fatura.VencimentoFatura:dd/MM/yyyy}";

            TxtTotalFatura.Text = fatura.TotalFatura.ToString("C2", _cultura);
            TxtTotalPago.Text = fatura.TotalPago.ToString("C2", _cultura);
            TxtSaldoFatura.Text = fatura.SaldoFatura.ToString("C2", _cultura);
            TxtStatusFatura.Text = fatura.StatusFatura;

            var itens = CartaoCreditoFaturaService.ListarLancamentosDaFatura(faturaUuid);
            ListaItens.ItemsSource = itens;
            TxtSemItens.Visibility = itens.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtQtdItens.Text = $"Total de lancamentos nesta fatura: {itens.Count}";
        }

        private void BtnFechar_Click(object sender, RoutedEventArgs e) => this.Close();
    }
}