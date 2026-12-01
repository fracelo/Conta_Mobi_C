using ContaMobi.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ContaMobi.Services
{
    public class ParametrosExtratoPdf
    {
        public string NomeConta { get; set; } = "TODAS AS CONTAS CORRENTES";
        public bool ExibirColunaConta { get; set; } = true;
        public DateTime DataInicio { get; set; }
        public DateTime DataFim { get; set; }
        public string FiltroDocumento { get; set; } = string.Empty;
        public decimal SaldoAnterior { get; set; }
        public decimal SaldoFinal { get; set; }
        public List<LancamentoConta> Lancamentos { get; set; } = new();
    }

    public static class ExtratoPdfService
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        // Dimensões A4 Retrato (em pontos: 1 pt = 1/72 polegada)
        private const double LarguraPagina = 595.0;
        private const double AlturaPagina = 842.0;
        private const double MargemEsq = 28.0;
        private const double MargemDir = 28.0;
        private const double LarguraUtil = LarguraPagina - MargemEsq - MargemDir; // 539 pt
        private const double TopoPagina = 812.0;
        private const double LimiteInferior = 48.0;

        public static string GerarExtratoPdf(ParametrosExtratoPdf parametros)
        {
            string pastaTemp = Path.Combine(Path.GetTempPath(), "ContaMobi", "Relatorios");
            Directory.CreateDirectory(pastaTemp);

            LimparTemporariosAntigos(pastaTemp);

            string nomeArquivo = $"Extrato_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
            string caminhoCompleto = Path.Combine(pastaTemp, nomeArquivo);

            var paginas = MontarPaginas(parametros);
            GravarArquivoPdf(caminhoCompleto, paginas);

            return caminhoCompleto;
        }

        private static void LimparTemporariosAntigos(string pastaTemp)
        {
            try
            {
                DateTime limite = DateTime.Now.AddDays(-1);
                foreach (string arquivo in Directory.GetFiles(pastaTemp, "*.pdf"))
                {
                    if (File.GetCreationTime(arquivo) < limite)
                    {
                        File.Delete(arquivo);
                    }
                }
            }
            catch
            {
                // Ignora arquivos em uso
            }
        }

        private static List<string> MontarPaginas(ParametrosExtratoPdf p)
        {
            var paginas = new List<StringBuilder>();
            var sb = new StringBuilder();
            paginas.Add(sb);

            double y = DesenharCabecalhoPagina(sb, p, primeiraPagina: true);

            // Linha de Saldo Anterior na primeira página
            DesenharRetanguloPreenchido(sb, MargemEsq, y - 15, LarguraUtil, 17, 0.94, 0.97, 0.95);
            DesenharTexto(sb, "F2", 8.5, MargemEsq + 4, y - 10, "Saldo Anterior:", 0.10, 0.25, 0.15);
            var corSaldoAnt = p.SaldoAnterior >= 0m ? (0.05, 0.40, 0.15) : (0.75, 0.10, 0.10);
            DesenharTextoDireita(sb, "F2", 8.5, MargemEsq + LarguraUtil - 4, y - 10,
                p.SaldoAnterior.ToString("C2", _cultura), corSaldoAnt.Item1, corSaldoAnt.Item2, corSaldoAnt.Item3);
            y -= 20;

            y = DesenharCabecalhoTabela(sb, p.ExibirColunaConta, y);

            // Agrupa os lançamentos por dia preservando a ordem cronológica
            var gruposPorDia = p.Lancamentos
                .GroupBy(l => l.DataLancamento.Date)
                .OrderBy(g => g.Key)
                .ToList();

            decimal saldoCorrente = p.SaldoAnterior;
            decimal totalCreditos = 0m;
            decimal totalDebitos = 0m;

            if (gruposPorDia.Count == 0)
            {
                DesenharTexto(sb, "F1", 9, MargemEsq + 4, y - 14,
                    "Nenhum lancamento encontrado para os filtros selecionados.", 0.35, 0.35, 0.35);
                y -= 24;
            }
            else
            {
                foreach (var grupoDia in gruposPorDia)
                {
                    foreach (var item in grupoDia)
                    {
                        if (y - 16 < LimiteInferior)
                        {
                            sb = new StringBuilder();
                            paginas.Add(sb);
                            y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
                            y = DesenharCabecalhoTabela(sb, p.ExibirColunaConta, y);
                        }

                        bool ehCredito = string.Equals(item.Tipo, "C", StringComparison.OrdinalIgnoreCase);
                        decimal valorAbs = Math.Abs(item.Valor);

                        if (ehCredito)
                        {
                            totalCreditos += valorAbs;
                            saldoCorrente += valorAbs;
                        }
                        else
                        {
                            totalDebitos += valorAbs;
                            saldoCorrente -= valorAbs;
                        }

                        DesenharLinhaLancamento(sb, item, saldoCorrente, p.ExibirColunaConta, y);
                        y -= 14;
                    }

                    // Garante espaço para a linha "Saldo Final do Dia:" + traço separador
                    if (y - 22 < LimiteInferior)
                    {
                        sb = new StringBuilder();
                        paginas.Add(sb);
                        y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
                        y = DesenharCabecalhoTabela(sb, p.ExibirColunaConta, y);
                    }

                    // Linha: Saldo Final do Dia:
                    y -= 2;
                    DesenharTexto(sb, "F2", 8, MargemEsq + 2, y - 9,
                        grupoDia.Key.ToString("dd/MM/yyyy"), 0.20, 0.20, 0.20);

                    DesenharTextoDireita(sb, "F2", 8.5, MargemEsq + LarguraUtil - 78, y - 9,
                        "Saldo Final do Dia:", 0.12, 0.12, 0.12);

                    var corSaldoDia = saldoCorrente >= 0m ? (0.05, 0.42, 0.15) : (0.75, 0.10, 0.10);
                    DesenharTextoDireita(sb, "F2", 8.5, MargemEsq + LarguraUtil - 2, y - 9,
                        saldoCorrente.ToString("C2", _cultura), corSaldoDia.Item1, corSaldoDia.Item2, corSaldoDia.Item3);

                    y -= 14;

                    // Traço separador logo abaixo da informação "Saldo Final do Dia:"
                    DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y, 0.85, 0.25, 0.25, 0.25);
                    y -= 6;
                }
            }

            // Bloco de Resumo Final do Extrato
            if (y - 62 < LimiteInferior)
            {
                sb = new StringBuilder();
                paginas.Add(sb);
                y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
            }

            y -= 6;
            double alturaBox = 54;
            DesenharRetanguloPreenchido(sb, MargemEsq, y - alturaBox, LarguraUtil, alturaBox, 0.95, 0.97, 0.95);
            DesenharRetanguloBorda(sb, MargemEsq, y - alturaBox, LarguraUtil, alturaBox, 0.6, 0.20, 0.45, 0.25);

            decimal saldoFinalExibir = string.IsNullOrWhiteSpace(p.FiltroDocumento) ? p.SaldoFinal : saldoCorrente;

            DesenharTexto(sb, "F2", 8.5, MargemEsq + 8, y - 14,
                $"Registros exibidos: {p.Lancamentos.Count}", 0.15, 0.15, 0.15);

            DesenharTexto(sb, "F1", 8, MargemEsq + 8, y - 28,
                $"Total Creditos (+): {totalCreditos.ToString("C2", _cultura)}", 0.05, 0.45, 0.15);

            DesenharTexto(sb, "F1", 8, MargemEsq + 8, y - 42,
                $"Total Debitos (-):  {totalDebitos.ToString("C2", _cultura)}", 0.75, 0.10, 0.10);

            DesenharTextoDireita(sb, "F2", 9.5, MargemEsq + LarguraUtil - 8, y - 22,
                "SALDO FINAL DO PERIODO:", 0.10, 0.25, 0.15);

            var corFinal = saldoFinalExibir >= 0m ? (0.05, 0.42, 0.15) : (0.75, 0.10, 0.10);
            DesenharTextoDireita(sb, "F2", 11, MargemEsq + LarguraUtil - 8, y - 39,
                saldoFinalExibir.ToString("C2", _cultura), corFinal.Item1, corFinal.Item2, corFinal.Item3);

            // Adiciona rodapé com numeração em todas as páginas
            int totalPaginas = paginas.Count;
            for (int i = 0; i < totalPaginas; i++)
            {
                var paginaSb = paginas[i];
                DesenharLinhaHorizontal(paginaSb, MargemEsq, MargemEsq + LarguraUtil, 34, 0.5, 0.70, 0.70, 0.70);
                DesenharTexto(paginaSb, "F1", 7.5, MargemEsq, 22,
                    $"Conta Mobi - Extrato emitido em {DateTime.Now:dd/MM/yyyy HH:mm}", 0.45, 0.45, 0.45);
                DesenharTextoDireita(paginaSb, "F1", 7.5, MargemEsq + LarguraUtil, 22,
                    $"Pagina {i + 1} de {totalPaginas}", 0.45, 0.45, 0.45);
            }

            return paginas.Select(x => x.ToString()).ToList();
        }

        private static double DesenharCabecalhoPagina(StringBuilder sb, ParametrosExtratoPdf p, bool primeiraPagina)
        {
            double y = TopoPagina;

            DesenharTexto(sb, "F2", 15, MargemEsq, y - 14, "EXTRATO", 0.05, 0.35, 0.15);
            DesenharTextoDireita(sb, "F2", 10, MargemEsq + LarguraUtil, y - 12, "CONTA MOBI", 0.25, 0.25, 0.25);

            y -= 20;
            DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y, 1.2, 0.05, 0.45, 0.20);
            y -= 13;

            string linhaConta = $"Conta: {TruncarTexto(p.NomeConta, 58)}";
            string linhaPeriodo = $"Periodo: {p.DataInicio:dd/MM/yyyy} a {p.DataFim:dd/MM/yyyy}";

            DesenharTexto(sb, "F2", 8.5, MargemEsq, y, linhaConta, 0.15, 0.15, 0.15);
            DesenharTextoDireita(sb, "F1", 8.5, MargemEsq + LarguraUtil, y, linhaPeriodo, 0.15, 0.15, 0.15);
            y -= 12;

            if (primeiraPagina && !string.IsNullOrWhiteSpace(p.FiltroDocumento))
            {
                DesenharTexto(sb, "F1", 8, MargemEsq, y,
                    $"Filtro Documento: {TruncarTexto(p.FiltroDocumento, 45)}", 0.35, 0.35, 0.35);
                y -= 11;
            }

            y -= 4;
            return y;
        }

        private static double DesenharCabecalhoTabela(StringBuilder sb, bool exibirConta, double y)
        {
            DesenharRetanguloPreenchido(sb, MargemEsq, y - 15, LarguraUtil, 16, 0.12, 0.28, 0.18);

            double x = MargemEsq + 2;
            double ty = y - 10.5;

            DesenharTexto(sb, "F2", 7.5, x, ty, "DATA", 1, 1, 1);
            x += 46;

            if (exibirConta)
            {
                DesenharTexto(sb, "F2", 7.5, x, ty, "CONTA", 1, 1, 1);
                x += 68;
                DesenharTexto(sb, "F2", 7.5, x, ty, "HISTORICO", 1, 1, 1);
                x += 136;
                DesenharTexto(sb, "F2", 7.5, x, ty, "DOC.", 1, 1, 1);
                x += 52;
                DesenharTexto(sb, "F2", 7.5, x, ty, "CATEGORIA", 1, 1, 1);
            }
            else
            {
                DesenharTexto(sb, "F2", 7.5, x, ty, "HISTORICO", 1, 1, 1);
                x += 192;
                DesenharTexto(sb, "F2", 7.5, x, ty, "DOC.", 1, 1, 1);
                x += 56;
                DesenharTexto(sb, "F2", 7.5, x, ty, "CATEGORIA", 1, 1, 1);
            }

            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 142, ty, "C/D", 1, 1, 1);
            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 74, ty, "VALOR", 1, 1, 1);
            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 2, ty, "SALDO", 1, 1, 1);

            return y - 18;
        }

        private static void DesenharLinhaLancamento(
            StringBuilder sb,
            LancamentoConta item,
            decimal saldoApos,
            bool exibirConta,
            double y)
        {
            double ty = y - 9.5;
            double x = MargemEsq + 2;

            bool ehCredito = string.Equals(item.Tipo, "C", StringComparison.OrdinalIgnoreCase);
            string sinal = ehCredito ? "+" : "-";
            string valorFmt = $"{sinal} {Math.Abs(item.Valor).ToString("N2", _cultura)}";
            string saldoFmt = saldoApos.ToString("N2", _cultura);

            DesenharTexto(sb, "F1", 7.5, x, ty, item.DataLancamento.ToString("dd/MM/yyyy"), 0.15, 0.15, 0.15);
            x += 46;

            if (exibirConta)
            {
                DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.DescricaoConta, 15), 0.25, 0.25, 0.25);
                x += 68;
                DesenharTexto(sb, "F1", 7.5, x, ty, TruncarTexto(item.Descricao, 31), 0.08, 0.08, 0.08);
                x += 136;
                DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.NumeroDocumentoFormatado, 11), 0.30, 0.30, 0.30);
                x += 52;
                DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.NomeCategoria, 18), 0.25, 0.25, 0.25);
            }
            else
            {
                DesenharTexto(sb, "F1", 7.5, x, ty, TruncarTexto(item.Descricao, 44), 0.08, 0.08, 0.08);
                x += 192;
                DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.NumeroDocumentoFormatado, 12), 0.30, 0.30, 0.30);
                x += 56;
                DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.NomeCategoria, 21), 0.25, 0.25, 0.25);
            }

            var corValor = ehCredito ? (0.05, 0.45, 0.15) : (0.75, 0.10, 0.10);
            var corSaldo = saldoApos >= 0m ? (0.10, 0.10, 0.10) : (0.75, 0.10, 0.10);

            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 144, ty,
                ehCredito ? "C" : "D", corValor.Item1, corValor.Item2, corValor.Item3);

            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 74, ty,
                valorFmt, corValor.Item1, corValor.Item2, corValor.Item3);

            DesenharTextoDireita(sb, "F1", 7.5, MargemEsq + LarguraUtil - 2, ty,
                saldoFmt, corSaldo.Item1, corSaldo.Item2, corSaldo.Item3);

            // Linha bem suave entre lançamentos do mesmo dia
            DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y - 13, 0.25, 0.88, 0.88, 0.88);
        }

        // =====================================================================
        // PRIMITIVAS DE DESENHO PDF (1.4 - ZERO DEPENDÊNCIAS)
        // =====================================================================

        private static void DesenharTexto(
            StringBuilder sb, string fonte, double tamanho, double x, double y,
            string texto, double r, double g, double b)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "BT /{0} {1:0.##} Tf {2:0.###} {3:0.###} {4:0.###} rg {5:0.##} {6:0.##} Td ({7}) Tj ET\n",
                fonte, tamanho, r, g, b, x, y, EscaparTextoPdf(texto));
        }

        private static void DesenharTextoDireita(
            StringBuilder sb, string fonte, double tamanho, double xDireita, double y,
            string texto, double r, double g, double b)
        {
            double larguraEstimada = EstimarLarguraTexto(texto, tamanho, fonte == "F2");
            double x = Math.Max(MargemEsq, xDireita - larguraEstimada);
            DesenharTexto(sb, fonte, tamanho, x, y, texto, r, g, b);
        }

        private static void DesenharLinhaHorizontal(
            StringBuilder sb, double x1, double x2, double y,
            double espessura, double r, double g, double b)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "{0:0.##} w {1:0.###} {2:0.###} {3:0.###} RG {4:0.##} {5:0.##} m {6:0.##} {5:0.##} l S\n",
                espessura, r, g, b, x1, y, x2);
        }

        private static void DesenharRetanguloPreenchido(
            StringBuilder sb, double x, double y, double largura, double altura,
            double r, double g, double b)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "{0:0.###} {1:0.###} {2:0.###} rg {3:0.##} {4:0.##} {5:0.##} {6:0.##} re f\n",
                r, g, b, x, y, largura, altura);
        }

        private static void DesenharRetanguloBorda(
            StringBuilder sb, double x, double y, double largura, double altura,
            double espessura, double r, double g, double b)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "{0:0.##} w {1:0.###} {2:0.###} {3:0.###} RG {4:0.##} {5:0.##} {6:0.##} {7:0.##} re S\n",
                espessura, r, g, b, x, y, largura, altura);
        }

        private static double EstimarLarguraTexto(string texto, double tamanho, bool negrito)
        {
            if (string.IsNullOrEmpty(texto)) return 0;

            double total = 0;
            foreach (char c in texto)
            {
                double fator = c switch
                {
                    ' ' or '.' or ',' or ':' or ';' or '!' or '|' or 'i' or 'l' or 'I' or '\'' => 0.28,
                    '-' or '(' or ')' or '/' or 't' or 'f' or 'r' or 'j' => 0.34,
                    >= '0' and <= '9' => 0.556,
                    '$' or '+' or '=' => 0.56,
                    'W' or 'M' => 0.88,
                    'm' or 'w' => 0.78,
                    >= 'A' and <= 'Z' => 0.67,
                    _ => 0.53
                };
                total += fator;
            }

            if (negrito) total *= 1.04;
            return total * tamanho;
        }

        private static string TruncarTexto(string? texto, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(texto)) return "-";
            string limpo = texto.Replace("\r", " ").Replace("\n", " ").Trim();
            if (limpo.Length <= maxChars) return limpo;
            return limpo[..(maxChars - 3)] + "...";
        }

        /// <summary>
        /// Converte texto UTF-16 para literal PDF em WinAnsiEncoding (suporta acentos em português).
        /// </summary>
        private static string EscaparTextoPdf(string? texto)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;

            var sb = new StringBuilder(texto.Length * 2);
            foreach (char c in texto)
            {
                int code = c switch
                {
                    '–' => 0x96,
                    '—' => 0x97,
                    '€' => 0x80,
                    '•' => 0x95,
                    '“' => 0x93,
                    '”' => 0x94,
                    '‘' => 0x91,
                    '’' => 0x92,
                    <= (char)255 => c,
                    _ => '?'
                };

                if (code == '(' || code == ')' || code == '\\')
                {
                    sb.Append('\\').Append((char)code);
                }
                else if (code >= 32 && code <= 126)
                {
                    sb.Append((char)code);
                }
                else
                {
                    sb.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
                }
            }
            return sb.ToString();
        }

        private static void GravarArquivoPdf(string caminho, List<string> conteudosPaginas)
        {
            using var ms = new MemoryStream();
            var offsets = new List<long> { 0 }; // índice 0 reservado para o objeto livre

            void Escrever(string s)
            {
                byte[] bytes = Encoding.ASCII.GetBytes(s);
                ms.Write(bytes, 0, bytes.Length);
            }

            void IniciarObj(int id)
            {
                while (offsets.Count <= id) offsets.Add(0);
                offsets[id] = ms.Position;
                Escrever($"{id} 0 obj\n");
            }

            Escrever("%PDF-1.4\n");

            // 1: Catalog
            IniciarObj(1);
            Escrever("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            // 2: Pages (kids: objetos 5, 7, 9, ...)
            int totalPaginas = conteudosPaginas.Count;
            var kidsIds = new List<int>();
            for (int i = 0; i < totalPaginas; i++)
                kidsIds.Add(5 + (i * 2));

            IniciarObj(2);
            Escrever($"<< /Type /Pages /Kids [{string.Join(" ", kidsIds.Select(id => $"{id} 0 R"))}] /Count {totalPaginas} >>\nendobj\n");

            // 3: Fonte Regular (Helvetica + WinAnsiEncoding)
            IniciarObj(3);
            Escrever("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");

            // 4: Fonte Negrito (Helvetica-Bold + WinAnsiEncoding)
            IniciarObj(4);
            Escrever("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");

            // Páginas e Streams
            for (int i = 0; i < totalPaginas; i++)
            {
                int pageObjId = 5 + (i * 2);
                int contentObjId = pageObjId + 1;
                string streamTexto = conteudosPaginas[i];
                int streamLen = Encoding.ASCII.GetByteCount(streamTexto);

                IniciarObj(pageObjId);
                Escrever(string.Format(CultureInfo.InvariantCulture,
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.##} {1:0.##}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {2} 0 R >>\nendobj\n",
                    LarguraPagina, AlturaPagina, contentObjId));

                IniciarObj(contentObjId);
                Escrever($"<< /Length {streamLen} >>\nstream\n{streamTexto}endstream\nendobj\n");
            }

            long xrefPos = ms.Position;
            int totalObjetos = offsets.Count;

            Escrever($"xref\n0 {totalObjetos}\n");
            Escrever("0000000000 65535 f \n");
            for (int id = 1; id < totalObjetos; id++)
            {
                Escrever($"{offsets[id]:D10} 00000 n \n");
            }

            Escrever($"trailer\n<< /Size {totalObjetos} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");

            File.WriteAllBytes(caminho, ms.ToArray());
        }
    }
}