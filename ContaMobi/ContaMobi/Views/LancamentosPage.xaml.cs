using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.EntityFrameworkCore;
using ContaMobi.Data;
using ContaMobi.Helpers;
using ContaMobi.Models;
using ContaMobi.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Windows.System;

namespace ContaMobi.Views
{
    public sealed partial class LancamentosPage : Page
    {
        private readonly CultureInfo _cultura = new("pt-BR");
        private readonly HashSet<string> _lancamentosConferidos = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string> _mapaEntidadesTexto = new(StringComparer.OrdinalIgnoreCase);
        private bool _formatandoData = false;

        // Estado atual da consulta para gerar o PDF fiel aos filtros da tela
        private List<LancamentoConta> _ultimosLancamentos = new();
        private decimal _ultimoSaldoAnterior = 0m;
        private decimal _ultimoSaldoFinal = 0m;
        private DateTime _ultimaDataInicio = DateTime.Today;
        private DateTime _ultimaDataFim = DateTime.Today;
        private string _ultimaContaNome = "TODAS AS CONTAS CORRENTES";
        private bool _todasContasSelecionadas = true;
        private string _ultimoFiltroTexto = string.Empty;

        public LancamentosPage()
        {
            this.InitializeComponent();

            TxtDataInicio.TextChanged += TxtData_TextChanged;
            TxtDataFim.TextChanged += TxtData_TextChanged;

            this.Loaded += (s, e) =>
            {
                _lancamentosConferidos.Clear();
                TransferenciaService.GarantirEstruturaTransferencia();
                CarregarMapaEntidades();
                CarregarComboContas();
                AtualizarDatasPorPeriodo();
                CarregarExtrato(preservarConferidos: false);
            };
        }

        private void CarregarMapaEntidades()
        {
            var mapa = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using var db = new AppDbContext();
                var entidades = db.Entidades.AsNoTracking().ToList();
                var propsTexto = typeof(Entidade).GetProperties()
                    .Where(p => p.PropertyType == typeof(string) &&
                                !p.Name.EndsWith("Uuid", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                foreach (var ent in entidades)
                {
                    if (string.IsNullOrWhiteSpace(ent.EntidadeUuid))
                        continue;

                    var partes = propsTexto
                        .Select(p => p.GetValue(ent) as string)
                        .Where(v => !string.IsNullOrWhiteSpace(v));

                    mapa[ent.EntidadeUuid] = string.Join(" ", partes);
                }
            }
            catch
            {
                // Mantém mapa vazio em caso de falha
            }

            _mapaEntidadesTexto = mapa;
        }

        private void CarregarComboContas()
        {
            using var db = new AppDbContext();
            var contas = db.ContasCorrentes
                .AsNoTracking()
                .Include(c => c.Banco)
                .OrderBy(c => c.Descricao)
                .ToList();

            CboFiltroConta.Items.Clear();
            CboFiltroConta.Items.Add(new ComboBoxItem
            {
                Content = "TODAS AS CONTAS CORRENTES",
                Tag = string.Empty,
                IsSelected = true
            });

            foreach (var c in contas)
            {
                CboFiltroConta.Items.Add(new ComboBoxItem
                {
                    Content = $"{c.Descricao} ({c.BancoFormatado})",
                    Tag = c.ContaUuid
                });
            }
        }

        private void AtualizarDatasPorPeriodo()
        {
            if (TxtDataInicio == null || TxtDataFim == null || CboFiltroPeriodo == null)
                return;

            string tagPeriodo = (CboFiltroPeriodo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "MES";
            DateTime hoje = DateTime.Today;

            if (tagPeriodo == "HOJE")
            {
                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.Text = hoje.ToString("dd/MM/yyyy");
                TxtDataFim.Text = hoje.ToString("dd/MM/yyyy");
            }
            else if (tagPeriodo == "SEMANA")
            {
                int diff = (7 + (hoje.DayOfWeek - DayOfWeek.Sunday)) % 7;
                DateTime inicioSemana = hoje.AddDays(-1 * diff);
                DateTime fimSemana = inicioSemana.AddDays(6);

                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.Text = inicioSemana.ToString("dd/MM/yyyy");
                TxtDataFim.Text = fimSemana.ToString("dd/MM/yyyy");
            }
            else if (tagPeriodo == "MES")
            {
                DateTime inicioMes = new DateTime(hoje.Year, hoje.Month, 1);
                DateTime fimMes = inicioMes.AddMonths(1).AddDays(-1);

                TxtDataInicio.IsEnabled = false;
                TxtDataFim.IsEnabled = false;
                TxtDataInicio.Text = inicioMes.ToString("dd/MM/yyyy");
                TxtDataFim.Text = fimMes.ToString("dd/MM/yyyy");
            }
            else
            {
                TxtDataInicio.IsEnabled = true;
                TxtDataFim.IsEnabled = true;
                if (string.IsNullOrWhiteSpace(TxtDataInicio.Text))
                    TxtDataInicio.Text = new DateTime(hoje.Year, hoje.Month, 1).ToString("dd/MM/yyyy");
                if (string.IsNullOrWhiteSpace(TxtDataFim.Text))
                    TxtDataFim.Text = hoje.ToString("dd/MM/yyyy");
            }
        }

        public void CarregarExtrato(bool preservarConferidos = true)
        {
            if (!this.IsLoaded || ListaLancamentos == null)
                return;

            if (preservarConferidos)
            {
                if (ListaLancamentos.ItemsSource is IEnumerable<LancamentoConta> listaAtual)
                {
                    foreach (var item in listaAtual)
                    {
                        if (string.IsNullOrWhiteSpace(item.LancamentoUuid))
                            continue;

                        if (item.Conferido)
                            _lancamentosConferidos.Add(item.LancamentoUuid);
                        else
                            _lancamentosConferidos.Remove(item.LancamentoUuid);
                    }
                }
            }
            else
            {
                _lancamentosConferidos.Clear();
            }

            if (!DateTime.TryParseExact(TxtDataInicio.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dtIni))
            {
                dtIni = DateTime.Today;
            }

            if (!DateTime.TryParseExact(TxtDataFim.Text.Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dtFim))
            {
                dtFim = dtIni;
            }

            var itemContaSel = CboFiltroConta.SelectedItem as ComboBoxItem;
            string? contaUuid = itemContaSel?.Tag?.ToString();
            string nomeContaSel = itemContaSel?.Content?.ToString() ?? "TODAS AS CONTAS CORRENTES";
            string filtroTexto = (TxtFiltroGeral?.Text ?? string.Empty).Trim();

            try
            {
                var resultado = MovimentacaoContaService.ListarLancamentosDoPeriodo(contaUuid, dtIni, dtFim);
                var listaExibicao = resultado.Lancamentos;

                if (!string.IsNullOrWhiteSpace(filtroTexto))
                {
                    listaExibicao = listaExibicao
                        .Where(l => CorrespondeAoFiltro(l, filtroTexto))
                        .ToList();
                }

                if (_lancamentosConferidos.Count > 0)
                {
                    foreach (var item in listaExibicao)
                    {
                        if (!string.IsNullOrWhiteSpace(item.LancamentoUuid) &&
                            _lancamentosConferidos.Contains(item.LancamentoUuid))
                        {
                            item.Conferido = true;
                        }
                    }
                }

                // Guarda o snapshot atual para exportação em PDF
                _ultimosLancamentos = listaExibicao;
                _ultimoSaldoAnterior = resultado.SaldoAnterior;
                _ultimoSaldoFinal = resultado.SaldoFinal;
                _ultimaDataInicio = dtIni;
                _ultimaDataFim = dtFim;
                _ultimaContaNome = nomeContaSel;
                _todasContasSelecionadas = string.IsNullOrWhiteSpace(contaUuid);
                _ultimoFiltroTexto = filtroTexto;

                ListaLancamentos.ItemsSource = listaExibicao;
                TxtSaldoAnterior.Text = $"Saldo Anterior..: {resultado.SaldoAnterior.ToString("C2", _cultura)}";
                TxtSaldoFinal.Text = $"Saldo Final..: {resultado.SaldoFinal.ToString("C2", _cultura)}";

                TxtResumoPeriodo.Text = $"EXIBINDO MOVIMENTACAO DE {dtIni:dd/MM/yyyy} ATE {dtFim:dd/MM/yyyy}";
                TxtTotalRegistros.Text = $"REGISTROS: {listaExibicao.Count}";
            }
            catch (Exception ex)
            {
                TxtResumoPeriodo.Text = $"ERRO AO CARREGAR EXTRATO: {ex.Message}";
            }
        }

        private bool CorrespondeAoFiltro(LancamentoConta lancamento, string termo)
        {
            // 1. Descrição (histórico)
            if (ContemIgnorandoAcentos(lancamento.Descricao, termo))
                return true;

            // 2. Documento
            if (ContemIgnorandoAcentos(lancamento.NumeroDocumento, termo) ||
                ContemIgnorandoAcentos(lancamento.NumeroDocumentoFormatado, termo))
                return true;

            // 3. Categoria
            if (ContemIgnorandoAcentos(lancamento.NomeCategoria, termo))
                return true;

            // 4. Entidade
            if (!string.IsNullOrWhiteSpace(lancamento.EntidadeUuid) &&
                _mapaEntidadesTexto.TryGetValue(lancamento.EntidadeUuid, out string? textoEntidade) &&
                ContemIgnorandoAcentos(textoEntidade, termo))
                return true;

            // 5. Valor (aceita 150, 150,50, 150.50, 1.250,00 ou R$ 150,00)
            if (CorrespondeAoValor(lancamento, termo))
                return true;

            return false;
        }

        private bool ContemIgnorandoAcentos(string? origem, string termo)
        {
            if (string.IsNullOrWhiteSpace(origem))
                return false;

            return _cultura.CompareInfo.IndexOf(
                origem,
                termo,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        }

        private bool CorrespondeAoValor(LancamentoConta lancamento, string termo)
        {
            if (ContemIgnorandoAcentos(lancamento.ValorFormatado, termo))
                return true;

            decimal valorAbs = Math.Abs(lancamento.Valor);
            string valorPtBr = valorAbs.ToString("N2", _cultura);
            string valorSemMilhar = valorAbs.ToString("F2", _cultura);
            string valorPonto = valorAbs.ToString("F2", CultureInfo.InvariantCulture);

            string termoLimpo = termo.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (string.IsNullOrWhiteSpace(termoLimpo))
                return false;

            if (valorPtBr.Contains(termoLimpo, StringComparison.OrdinalIgnoreCase) ||
                valorSemMilhar.Contains(termoLimpo, StringComparison.OrdinalIgnoreCase) ||
                valorPonto.Contains(termoLimpo, StringComparison.OrdinalIgnoreCase))
                return true;

            if (decimal.TryParse(termoLimpo, NumberStyles.Number, _cultura, out decimal valorDigitado) &&
                valorAbs == Math.Abs(valorDigitado))
                return true;

            return false;
        }

        private async void BtnExtratoPdf_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CarregarExtrato();

                var parametrosExtrato = new ParametrosExtratoPdf
                {
                    NomeConta = _ultimaContaNome,
                    ExibirColunaConta = _todasContasSelecionadas,
                    DataInicio = _ultimaDataInicio,
                    DataFim = _ultimaDataFim,
                    FiltroDocumento = _ultimoFiltroTexto,
                    SaldoAnterior = _ultimoSaldoAnterior,
                    SaldoFinal = _ultimoSaldoFinal,
                    Lancamentos = _ultimosLancamentos
                };

                string caminhoTempPdf = ExtratoPdfService.GerarExtratoPdf(parametrosExtrato);

                Frame.Navigate(typeof(VisualizadorPdfPage), new ParametrosVisualizadorPdf
                {
                    Titulo = "EXTRATO",
                    Subtitulo = $"{_ultimaContaNome} | Periodo: {_ultimaDataInicio:dd/MM/yyyy} a {_ultimaDataFim:dd/MM/yyyy}",
                    NomeArquivoSugerido = $"Extrato_{_ultimaDataInicio:yyyyMMdd}_{_ultimaDataFim:yyyyMMdd}",
                    CaminhoArquivoTemp = caminhoTempPdf
                });
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "ERRO AO GERAR EXTRATO PDF",
                    Content = $"Nao foi possivel gerar o arquivo PDF:\n{ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private void CboFiltroConta_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (this.IsLoaded)
            {
                CarregarExtrato(preservarConferidos: false);
            }
        }

        private void CboFiltroPeriodo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (this.IsLoaded)
            {
                AtualizarDatasPorPeriodo();
                CarregarExtrato();
            }
        }

        private void TxtFiltroGeral_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (this.IsLoaded)
            {
                CarregarExtrato();
            }
        }

        private void BtnFiltrar_Click(object sender, RoutedEventArgs e)
        {
            CarregarMapaEntidades();
            CarregarExtrato();
        }

        private void BtnIncluir_Click(object sender, RoutedEventArgs e)
        {
            string? contaSelecionada = (CboFiltroConta.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var janela = new LancamentoEditWindow(contaSelecionada);
            janela.Closed += (s, ev) =>
            {
                CarregarMapaEntidades();
                CarregarExtrato();
            };
            UIThemeHelper.AbrirModal(janela);
        }

        private async void BtnEditarLinha_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not LancamentoConta lancamento)
                return;

            if (lancamento.EhTransferencia || lancamento.CategoriaUuid == TransferenciaService.CategoriaTransferenciaUuid)
            {
                var aviso = new ContentDialog
                {
                    Title = "TRANSFERENCIA ENTRE CONTAS",
                    Content = "Lancamentos de transferencia nao podem ser editados individualmente. Exclua a transferencia (DEL) e lance novamente.",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await aviso.ShowAsync();
                return;
            }

            var janela = new LancamentoEditWindow(lancamento);
            janela.Closed += (s, ev) =>
            {
                CarregarMapaEntidades();
                CarregarExtrato();
            };
            UIThemeHelper.AbrirModal(janela);
        }

        private void BtnTransferencia_Click(object sender, RoutedEventArgs e)
        {
            string? contaSelecionada = (CboFiltroConta.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var modal = new TransferenciaWindow(string.IsNullOrWhiteSpace(contaSelecionada) ? null : contaSelecionada);
            modal.Closed += (s, ev) =>
            {
                if (modal.TransferenciaConfirmada)
                {
                    CarregarExtrato();
                }
            };
            UIThemeHelper.AbrirModal(modal);
        }

        private async void ListaLancamentos_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F2)
            {
                BtnIncluir_Click(sender, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.F4)
            {
                BtnTransferencia_Click(sender, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.F6)
            {
                BtnExtratoPdf_Click(sender, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Delete && ListaLancamentos.SelectedItem is LancamentoConta selecionado)
            {
                e.Handled = true;

                if (selecionado.EhTransferencia && !string.IsNullOrWhiteSpace(selecionado.TransferenciaUuid))
                {
                    var dialog = new ContentDialog
                    {
                        Title = "Excluir transferência entre contas",
                        Content = "Este lançamento faz parte de uma transferência interna.\nAo excluir, tanto a saída na conta de origem quanto a entrada na conta de destino serão removidas.\n\nDeseja continuar?",
                        PrimaryButtonText = "Sim, excluir ambos",
                        CloseButtonText = "Cancelar",
                        DefaultButton = ContentDialogButton.Close,
                        XamlRoot = this.XamlRoot
                    };

                    var confirmacao = await dialog.ShowAsync();
                    if (confirmacao != ContentDialogResult.Primary)
                        return;

                    using var db = new AppDbContext();
                    var idsPar = db.Set<LancamentoConta>()
                        .AsNoTracking()
                        .Where(l => l.TransferenciaUuid == selecionado.TransferenciaUuid)
                        .Select(l => l.LancamentoUuid)
                        .ToList();

                    foreach (var id in idsPar)
                    {
                        MovimentacaoContaService.ExcluirLancamento(id);
                    }
                }
                else
                {
                    MovimentacaoContaService.ExcluirLancamento(selecionado.LancamentoUuid);
                }

                CarregarExtrato();
            }
        }

        private void TxtData_TextChanged(object sender, TextChangedEventArgs e)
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