using ContaMobi.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ContaMobi.Services
{
    public static class RelatorioContasPRPdfService
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        // A4 Paisagem (842 x 595 pt) para caber todas as colunas com folga
        private const int PageWidth = 842;
        private const int PageHeight = 595;
        private const int MarginLeft = 28;
        private const int MarginRight = 28;
        private const int MarginTop = 34;
        private const int MarginBottom = 34;

        public static string GerarRelatorioAgrupadoPorData(
            IEnumerable<ContaPR> registros,
            string tipoModulo,
            bool agruparPorCadastro,
            bool ascendente,
            string periodoTexto,
            string contaFiltro,
            string situacaoFiltro)
        {
            var lista = registros?.ToList() ?? new List<ContaPR>();
            bool ehReceber = string.Equals(tipoModulo, "R", StringComparison.OrdinalIgnoreCase);

            string tituloModulo = ehReceber ? "CONTAS A RECEBER" : "CONTAS A PAGAR";
            string rotuloDataGrupo = agruparPorCadastro ? "DATA DE CADASTRO" : "DATA DE VENCIMENTO";
            string rotuloQuitado = ehReceber ? "RECEBIDO" : "PAGO";
            string direcaoTexto = ascendente ? "Crescente" : "Decrescente";

            // Agrupa sempre pela data selecionada na tela (Cadastro ou Vencimento)
            var gruposBase = lista.GroupBy(c => agruparPorCadastro ? c.DataLancamento.Date : c.DataVencimento.Date);
            var gruposOrdenados = ascendente
                ? gruposBase.OrderBy(g => g.Key).ToList()
                : gruposBase.OrderByDescending(g => g.Key).ToList();

            var paginas = new List<StringBuilder>();
            StringBuilder? paginaAtual = null;
            int y = 0;
            int numeroPagina = 0;

            void NovaPagina()
            {
                numeroPagina++;
                paginaAtual = new StringBuilder();
                paginas.Add(paginaAtual);
                y = PageHeight - MarginTop;

                // Cabeçalho do relatório
                EscreverTexto(paginaAtual, MarginLeft, y, 13, true, $"CONTA MOBI - RELATORIO DE {tituloModulo}");
                EscreverTexto(paginaAtual, PageWidth - MarginRight - 175, y, 8, false, $"Emitido em: {DateTime.Now:dd/MM/yyyy HH:mm} | Pag. {numeroPagina}");
                y -= 15;

                EscreverTexto(paginaAtual, MarginLeft, y, 8.5, false,
                    $"Agrupado por: {rotuloDataGrupo} ({direcaoTexto}) | Periodo: {periodoTexto} | Conta: {Truncar(contaFiltro, 34)} | Situacao: {situacaoFiltro}");
                y -= 10;

                DesenharLinha(paginaAtual, MarginLeft, y, PageWidth - MarginRight, y, 0.8);
                y -= 14;

                // Cabeçalho da tabela
                DesenharRetangulo(paginaAtual, MarginLeft, y - 4, PageWidth - MarginLeft - MarginRight, 16, 0.90);
                EscreverTexto(paginaAtual, 32, y, 7.5, true, "CADASTRO");
                EscreverTexto(paginaAtual, 86, y, 7.5, true, "VENCIMENTO");
                EscreverTexto(paginaAtual, 146, y, 7.5, true, "PARC.");
                EscreverTexto(paginaAtual, 180, y, 7.5, true, "DESCRICAO");
                EscreverTexto(paginaAtual, 385, y, 7.5, true, "DOCUMENTO");
                EscreverTexto(paginaAtual, 470, y, 7.5, true, "ENTIDADE");
                EscreverTexto(paginaAtual, 595, y, 7.5, true, "VALOR");
                EscreverTexto(paginaAtual, 658, y, 7.5, true, "ENCARGOS");
                EscreverTexto(paginaAtual, 718, y, 7.5, true, rotuloQuitado);
                EscreverTexto(paginaAtual, 775, y, 7.5, true, "STATUS");
                y -= 18;
            }

            void GarantirEspaco(int alturaNecessaria)
            {
                if (paginaAtual == null || (y - alturaNecessaria) < MarginBottom)
                    NovaPagina();
            }

            NovaPagina();

            decimal totalGeralValor = 0m;
            decimal totalGeralEncargos = 0m;
            decimal totalGeralPago = 0m;
            decimal totalGeralAberto = 0m;

            foreach (var grupo in gruposOrdenados)
            {
                var itensDia = grupo.OrderBy(c => c.Descricao).ThenBy(c => c.NumeroParcela).ToList();

                // Garante espaço para o título do dia + pelo menos 1 item
                GarantirEspaco(34);

                // Faixa do grupo (data do dia)
                DesenharRetangulo(paginaAtual!, MarginLeft, y - 4, PageWidth - MarginLeft - MarginRight, 15, 0.95);
                EscreverTexto(paginaAtual!, MarginLeft + 4, y, 8.5, true,
                    $"{rotuloDataGrupo}: {grupo.Key:dd/MM/yyyy} ({itensDia.Count} {(itensDia.Count == 1 ? "titulo" : "titulos")})");
                y -= 17;

                decimal diaValor = 0m;
                decimal diaEncargos = 0m;
                decimal diaPago = 0m;
                decimal diaAberto = 0m;

                foreach (var item in itensDia)
                {
                    GarantirEspaco(16);

                    decimal encargos = item.Multa + item.Juro + item.Acrescimo - item.Desconto;
                    diaValor += item.Valor;
                    diaEncargos += encargos;
                    diaPago += item.ValorPago;
                    if (!item.EstaQuitado)
                        diaAberto += item.Valor;

                    EscreverTexto(paginaAtual!, 32, y, 7.5, false, item.DataLancamentoFormatada);
                    EscreverTexto(paginaAtual!, 86, y, 7.5, false, item.DataVencimentoFormatada);
                    EscreverTexto(paginaAtual!, 146, y, 7.5, false, item.ParcelaFormatada);
                    EscreverTexto(paginaAtual!, 180, y, 7.5, false, Truncar(item.Descricao, 38));
                    EscreverTexto(paginaAtual!, 385, y, 7.5, false, Truncar(item.NumeroDocumentoFormatado, 16));
                    EscreverTexto(paginaAtual!, 470, y, 7.5, false, Truncar(item.NomeEntidade, 22));
                    EscreverTexto(paginaAtual!, 595, y, 7.5, false, FormatarMoeda(item.Valor));
                    EscreverTexto(paginaAtual!, 658, y, 7.5, false, FormatarMoeda(encargos));
                    EscreverTexto(paginaAtual!, 718, y, 7.5, false, FormatarMoeda(item.ValorPago));
                    EscreverTexto(paginaAtual!, 775, y, 7.5, true, item.StatusTexto);

                    y -= 13;
                }

                // Linha de Subtotal do Dia
                GarantirEspaco(22);
                DesenharLinha(paginaAtual!, MarginLeft, y + 8, PageWidth - MarginRight, y + 8, 0.4);
                EscreverTexto(paginaAtual!, 180, y - 2, 8, true,
                    $"TOTAL DO DIA {grupo.Key:dd/MM/yyyy} (Em Aberto: {FormatarMoeda(diaAberto)})");
                EscreverTexto(paginaAtual!, 595, y - 2, 8, true, FormatarMoeda(diaValor));
                EscreverTexto(paginaAtual!, 658, y - 2, 8, true, FormatarMoeda(diaEncargos));
                EscreverTexto(paginaAtual!, 718, y - 2, 8, true, FormatarMoeda(diaPago));
                y -= 18;

                totalGeralValor += diaValor;
                totalGeralEncargos += diaEncargos;
                totalGeralPago += diaPago;
                totalGeralAberto += diaAberto;
            }

            // Resumo Geral no rodapé final
            GarantirEspaco(34);
            DesenharRetangulo(paginaAtual!, MarginLeft, y - 10, PageWidth - MarginLeft - MarginRight, 22, 0.88);
            EscreverTexto(paginaAtual!, MarginLeft + 6, y - 2, 9, true,
                $"TOTAL GERAL ({lista.Count} registros)  |  Em Aberto: {FormatarMoeda(totalGeralAberto)}");
            EscreverTexto(paginaAtual!, 595, y - 2, 9, true, FormatarMoeda(totalGeralValor));
            EscreverTexto(paginaAtual!, 658, y - 2, 9, true, FormatarMoeda(totalGeralEncargos));
            EscreverTexto(paginaAtual!, 718, y - 2, 9, true, FormatarMoeda(totalGeralPago));

            string pastaRelatorios = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ContaMobi",
                "Relatorios");

            Directory.CreateDirectory(pastaRelatorios);

            string sufixoGrupo = agruparPorCadastro ? "Cadastro" : "Vencimento";
            string nomeArquivo = $"Relatorio_{(ehReceber ? "Receber" : "Pagar")}_Por{sufixoGrupo}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
            string caminhoCompleto = Path.Combine(pastaRelatorios, nomeArquivo);

            SalvarPdf(caminhoCompleto, paginas);
            return caminhoCompleto;
        }

        private static string FormatarMoeda(decimal valor) =>
            valor.ToString("N2", _cultura);

        private static string Truncar(string? texto, int max)
        {
            if (string.IsNullOrWhiteSpace(texto)) return "-";
            string limpo = texto.Trim();
            return limpo.Length <= max ? limpo : limpo.Substring(0, max - 2) + "..";
        }

        private static void EscreverTexto(StringBuilder sb, double x, double y, double fontSize, bool negrito, string texto)
        {
            string fonte = negrito ? "/F2" : "/F1";
            string escaped = EscaparPdf(texto);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "BT {0} {1:0.##} Tf 0 0 0 rg {2:0.##} {3:0.##} Td ({4}) Tj ET\n",
                fonte, fontSize, x, y, escaped);
        }

        private static void DesenharLinha(StringBuilder sb, double x1, double y1, double x2, double y2, double espessura)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "q {0:0.##} w 0.4 0.4 0.4 RG {1:0.##} {2:0.##} m {3:0.##} {4:0.##} l S Q\n",
                espessura, x1, y1, x2, y2);
        }

        private static void DesenharRetangulo(StringBuilder sb, double x, double y, double w, double h, double cinza)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "q {0:0.##} g {1:0.##} {2:0.##} {3:0.##} {4:0.##} re f Q\n",
                cinza, x, y, w, h);
        }

        private static string EscaparPdf(string texto)
        {
            var sb = new StringBuilder(texto.Length + 8);
            foreach (char c in texto)
            {
                if (c == '\\' || c == '(' || c == ')')
                {
                    sb.Append('\\');
                    sb.Append(c);
                }
                else if (c <= 255)
                {
                    sb.Append(c);
                }
                else
                {
                    sb.Append(' ');
                }
            }
            return sb.ToString();
        }

        private static void SalvarPdf(string caminhoArquivo, List<StringBuilder> paginas)
        {
            var latin1 = Encoding.Latin1;
            var objetos = new List<byte[]>();

            // 1: Catalog | 2: Pages | 3: Font Regular | 4: Font Bold
            objetos.Add(latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"));
            objetos.Add(Array.Empty<byte>()); // Placeholder para Pages (obj 2)
            objetos.Add(latin1.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
            objetos.Add(latin1.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));

            var kidsRefs = new List<string>();
            foreach (var pag in paginas)
            {
                byte[] streamBytes = latin1.GetBytes(pag.ToString());
                int contentObjNum = objetos.Count + 1;

                var contentHeader = latin1.GetBytes($"<< /Length {streamBytes.Length} >>\nstream\n");
                var contentFooter = latin1.GetBytes("\nendstream");
                var contentFull = new byte[contentHeader.Length + streamBytes.Length + contentFooter.Length];
                Buffer.BlockCopy(contentHeader, 0, contentFull, 0, contentHeader.Length);
                Buffer.BlockCopy(streamBytes, 0, contentFull, contentHeader.Length, streamBytes.Length);
                Buffer.BlockCopy(contentFooter, 0, contentFull, contentHeader.Length + streamBytes.Length, contentFooter.Length);
                objetos.Add(contentFull);

                int pageObjNum = objetos.Count + 1;
                kidsRefs.Add($"{pageObjNum} 0 R");
                objetos.Add(latin1.GetBytes(
                    $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] " +
                    $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentObjNum} 0 R >>"));
            }

            objetos[1] = latin1.GetBytes($"<< /Type /Pages /Kids [{string.Join(" ", kidsRefs)}] /Count {paginas.Count} >>");

            using var fs = new FileStream(caminhoArquivo, FileMode.Create, FileAccess.Write, FileShare.None);
            var header = latin1.GetBytes("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");
            fs.Write(header, 0, header.Length);

            var offsets = new List<long> { 0 };
            for (int i = 0; i < objetos.Count; i++)
            {
                offsets.Add(fs.Position);
                byte[] objStart = latin1.GetBytes($"{i + 1} 0 obj\n");
                byte[] objEnd = latin1.GetBytes("\nendobj\n");
                fs.Write(objStart, 0, objStart.Length);
                fs.Write(objetos[i], 0, objetos[i].Length);
                fs.Write(objEnd, 0, objEnd.Length);
            }

            long xrefPos = fs.Position;
            var xref = new StringBuilder();
            xref.AppendLine($"xref\n0 {objetos.Count + 1}");
            xref.AppendLine("0000000000 65535 f ");
            for (int i = 1; i <= objetos.Count; i++)
                xref.AppendLine($"{offsets[i]:D10} 00000 n ");

            xref.AppendLine("trailer");
            xref.AppendLine($"<< /Size {objetos.Count + 1} /Root 1 0 R >>");
            xref.AppendLine("startxref");
            xref.AppendLine(xrefPos.ToString(CultureInfo.InvariantCulture));
            xref.AppendLine("%%EOF");

            byte[] xrefBytes = latin1.GetBytes(xref.ToString());
            fs.Write(xrefBytes, 0, xrefBytes.Length);
        }
    }
}