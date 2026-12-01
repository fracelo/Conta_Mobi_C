using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
using Microsoft.Web.WebView2.Core;

namespace ContaMobi.Views
{
    public class ParametrosVisualizadorPdf
    {
        public string Titulo { get; set; } = "RELATORIO";
        public string Subtitulo { get; set; } = "PRE-VISUALIZACAO DE DOCUMENTO PDF";
        public string NomeArquivoSugerido { get; set; } = $"Relatorio_{DateTime.Now:yyyyMMdd_HHmm}";
        public string CaminhoArquivoTemp { get; set; } = string.Empty;
    }

    public sealed partial class VisualizadorPdfPage : Page
    {
        private ParametrosVisualizadorPdf? _parametros;

        public VisualizadorPdfPage()
        {
            this.InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is not ParametrosVisualizadorPdf parametros ||
                string.IsNullOrWhiteSpace(parametros.CaminhoArquivoTemp) ||
                !File.Exists(parametros.CaminhoArquivoTemp))
            {
                TxtStatusRelatorio.Text = "> [ERRO] Arquivo PDF nao encontrado para visualizacao.";
                return;
            }

            _parametros = parametros;
            TxtTituloRelatorio.Text = $"[ RELATORIO // {parametros.Titulo.ToUpperInvariant()} ]";
            TxtSubtituloRelatorio.Text = parametros.Subtitulo;
            TxtStatusRelatorio.Text = "> Carregando visualizacao do PDF...";

            try
            {
                await PdfWebView.EnsureCoreWebView2Async();
                PdfWebView.Source = new Uri(parametros.CaminhoArquivoTemp);
                TxtStatusRelatorio.Text = "> Relatorio carregado. Use [IMPRIMIR] ou [SALVAR PDF] acima.";
            }
            catch (Exception ex)
            {
                TxtStatusRelatorio.Text = $"> [ERRO] Falha ao iniciar visualizador WebView2: {ex.Message}";
            }
        }

        private void BtnImprimir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (PdfWebView.CoreWebView2 != null)
                {
                    PdfWebView.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                    TxtStatusRelatorio.Text = "> Dialogo de impressao aberto.";
                }
            }
            catch (Exception ex)
            {
                TxtStatusRelatorio.Text = $"> [ERRO IMPRESSAO] {ex.Message}";
            }
        }

        private async void BtnSalvarPdf_Click(object sender, RoutedEventArgs e)
        {
            if (_parametros == null || !File.Exists(_parametros.CaminhoArquivoTemp))
                return;

            try
            {
                var savePicker = new FileSavePicker
                {
                    SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                    SuggestedFileName = _parametros.NomeArquivoSugerido
                };
                savePicker.FileTypeChoices.Add("Documento PDF", new List<string> { ".pdf" });

                IntPtr hwnd = Process.GetCurrentProcess().MainWindowHandle;
                InitializeWithWindow.Initialize(savePicker, hwnd);

                StorageFile? arquivoDestino = await savePicker.PickSaveFileAsync();
                if (arquivoDestino == null)
                    return;

                File.Copy(_parametros.CaminhoArquivoTemp, arquivoDestino.Path, overwrite: true);
                TxtStatusRelatorio.Text = $"> [OK] PDF salvo em: {arquivoDestino.Path}";
            }
            catch (Exception ex)
            {
                var erro = new ContentDialog
                {
                    Title = "ERRO AO SALVAR PDF",
                    Content = $"Nao foi possivel salvar o arquivo:\n{ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await erro.ShowAsync();
            }
        }

        private void BtnVoltar_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);

            try
            {
                PdfWebView?.Close();
            }
            catch
            {
                // Ignora caso o WebView2 ainda não tenha sido inicializado
            }
        }
    }
}