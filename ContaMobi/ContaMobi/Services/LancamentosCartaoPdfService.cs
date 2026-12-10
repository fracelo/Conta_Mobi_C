using ContaMobi.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ContaMobi.Services
{
    public class ParametrosRelatorioCartaoPdf
    {
        public string FiltroCartaoNome { get; set; } = "[ TODOS OS CARTOES ]";
        public string FiltroCompetenciaNome { get; set; } = "[ TODAS AS FATURAS ]";
        public string FiltroBusca { get; set; } = string.Empty;
        public decimal LimiteTotal { get; set; }
        public decimal LimiteUtilizado { get; set; }
        public decimal LimiteDisponivel { get; set; }
        public decimal TotalFiltro { get; set; }
        public List<LancamentoCartaoGridItem> Registros { get; set; } = new();
    }

    public static class LancamentosCartaoPdfService
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        // Dimensões A4 Retrato (em pontos)
        private const double LarguraPagina = 595.0;
        private const double AlturaPagina = 842.0;
        private const double MargemEsq = 28.0;
        private const double MargemDir = 28.0;
        private const double LarguraUtil = LarguraPagina - MargemEsq - MargemDir; // 539 pt
        private const double TopoPagina = 812.0;
        private const double LimiteInferior = 48.0;

        public static string GerarRelatorioPdf(ParametrosRelatorioCartaoPdf parametros)
        {
            string pastaTemp = Path.Combine(Path.GetTempPath(), "ContaMobi", "Relatorios");
            Directory.CreateDirectory(pastaTemp);

            LimparTemporariosAntigos(pastaTemp);

            string nomeArquivo = $"LancamentosCartao_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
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

        private static List<string> MontarPaginas(ParametrosRelatorioCartaoPdf p)
        {
            var paginas = new List<StringBuilder>();
            var sb = new StringBuilder();
            paginas.Add(sb);

            double y = DesenharCabecalhoPagina(sb, p, primeiraPagina: true);

            // Faixa de resumo de limites na primeira página
            y = DesenharFaixaResumoLimites(sb, p, y);
            y = DesenharCabecalhoTabela(sb, y);

            if (p.Registros == null || p.Registros.Count == 0)
            {
                DesenharTexto(sb, "F1", 9, MargemEsq + 4, y - 14,
                    "Nenhum lancamento encontrado para os filtros selecionados.", 0.35, 0.35, 0.35);
                y -= 24;
            }
            else
            {
                // Agrupa por Cartão + Competência da Fatura mantendo a ordem exibida na tela
                var grupos = p.Registros
                    .GroupBy(r => new
                    {
                        Cartao = r.NomeCartao ?? "-",
                        Competencia = r.CompetenciaFatura ?? "-",
                        Status = r.StatusFatura ?? string.Empty
                    })
                    .ToList();

                foreach (var grupo in grupos)
                {
                    // Garante espaço para o cabeçalho do grupo + pelo menos 1 linha
                    if (y - 34 < LimiteInferior)
                    {
                        sb = new StringBuilder();
                        paginas.Add(sb);
                        y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
                        y = DesenharCabecalhoTabela(sb, y);
                    }

                    // Cabeçalho do grupo (Cartão / Fatura / Status)
                    DesenharRetanguloPreenchido(sb, MargemEsq, y - 15, LarguraUtil, 16, 0.93, 0.96, 0.94);
                    string tituloGrupo = $"{grupo.Key.Cartao}   |   Fatura: {grupo.Key.Competencia}";
                    DesenharTexto(sb, "F2", 8, MargemEsq + 4, y - 10.5,
                        TruncarTexto(tituloGrupo, 72), 0.08, 0.30, 0.16);

                    if (!string.IsNullOrWhiteSpace(grupo.Key.Status))
                    {
                        DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 4, y - 10.5,
                            grupo.Key.Status.ToUpperInvariant(), 0.25, 0.25, 0.25);
                    }

                    y -= 18;

                    decimal subtotalGrupo = 0m;
                    int qtdGrupo = 0;

                    foreach (var item in grupo)
                    {
                        if (y - 16 < LimiteInferior)
                        {
                            sb = new StringBuilder();
                            paginas.Add(sb);
                            y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
                            y = DesenharCabecalhoTabela(sb, y);
                        }

                        subtotalGrupo += ConverterValorMonetario(item.ValorParcelaFormatado);
                        qtdGrupo++;

                        DesenharLinhaLancamento(sb, item, y);
                        y -= 14;
                    }

                    // Espaço para linha de subtotal + traço separador
                    if (y - 22 < LimiteInferior)
                    {
                        sb = new StringBuilder();
                        paginas.Add(sb);
                        y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
                        y = DesenharCabecalhoTabela(sb, y);
                    }

                    y -= 2;
                    DesenharTexto(sb, "F1", 7.5, MargemEsq + 4, y - 9,
                        $"Itens na fatura: {qtdGrupo}", 0.35, 0.35, 0.35);

                    DesenharTextoDireita(sb, "F2", 8.2, MargemEsq + LarguraUtil - 78, y - 9,
                        "Subtotal Cartao/Fatura:", 0.12, 0.12, 0.12);

                    DesenharTextoDireita(sb, "F2", 8.2, MargemEsq + LarguraUtil - 2, y - 9,
                        subtotalGrupo.ToString("C2", _cultura), 0.72, 0.12, 0.12);

                    y -= 14;

                    // Traço separador abaixo do subtotal
                    DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y, 0.85, 0.25, 0.25, 0.25);
                    y -= 6;
                }
            }

            // Box de Total Geral
            if (y - 46 < LimiteInferior)
            {
                sb = new StringBuilder();
                paginas.Add(sb);
                y = DesenharCabecalhoPagina(sb, p, primeiraPagina: false);
            }

            y -= 6;
            double alturaBox = 38;
            DesenharRetanguloPreenchido(sb, MargemEsq, y - alturaBox, LarguraUtil, alturaBox, 0.95, 0.97, 0.95);
            DesenharRetanguloBorda(sb, MargemEsq, y - alturaBox, LarguraUtil, alturaBox, 0.6, 0.20, 0.45, 0.25);

            DesenharTexto(sb, "F2", 8.5, MargemEsq + 8, y - 15,
                $"Total de lancamentos listados: {p.Registros?.Count ?? 0}", 0.15, 0.15, 0.15);

            DesenharTexto(sb, "F1", 7.8, MargemEsq + 8, y - 28,
                $"Limite disponivel atual: {p.LimiteDisponivel.ToString("C2", _cultura)}", 0.15, 0.38, 0.20);

            DesenharTextoDireita(sb, "F2", 8.5, MargemEsq + LarguraUtil - 8, y - 14,
                "TOTAL GERAL DO FILTRO:", 0.15, 0.15, 0.15);

            DesenharTextoDireita(sb, "F2", 11, MargemEsq + LarguraUtil - 8, y - 30,
                p.TotalFiltro.ToString("C2", _cultura), 0.75, 0.10, 0.10);

            // Rodapé com numeração em todas as páginas
            int totalPaginas = paginas.Count;
            for (int i = 0; i < totalPaginas; i++)
            {
                var paginaSb = paginas[i];
                DesenharLinhaHorizontal(paginaSb, MargemEsq, MargemEsq + LarguraUtil, 34, 0.5, 0.70, 0.70, 0.70);
                DesenharTexto(paginaSb, "F1", 7.5, MargemEsq, 22,
                    $"Conta Mobi - Lancamentos de Cartoes emitido em {DateTime.Now:dd/MM/yyyy HH:mm}", 0.45, 0.45, 0.45);
                DesenharTextoDireita(paginaSb, "F1", 7.5, MargemEsq + LarguraUtil, 22,
                    $"Pagina {i + 1} de {totalPaginas}", 0.45, 0.45, 0.45);
            }

            return paginas.Select(x => x.ToString()).ToList();
        }

        private static double DesenharCabecalhoPagina(StringBuilder sb, ParametrosRelatorioCartaoPdf p, bool primeiraPagina)
        {
            double y = TopoPagina;

            DesenharTexto(sb, "F2", 14, MargemEsq, y - 14, "LANCAMENTOS EM CARTOES DE CREDITO", 0.05, 0.35, 0.15);
            DesenharTextoDireita(sb, "F2", 10, MargemEsq + LarguraUtil, y - 12, "CONTA MOBI", 0.25, 0.25, 0.25);

            y -= 20;
            DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y, 1.2, 0.05, 0.45, 0.20);
            y -= 13;

            DesenharTexto(sb, "F2", 8.2, MargemEsq, y,
                $"Cartao: {TruncarTexto(p.FiltroCartaoNome, 48)}", 0.15, 0.15, 0.15);

            DesenharTextoDireita(sb, "F1", 8.2, MargemEsq + LarguraUtil, y,
                $"Competencia: {TruncarTexto(p.FiltroCompetenciaNome, 28)}", 0.15, 0.15, 0.15);
            y -= 12;

            if (primeiraPagina && !string.IsNullOrWhiteSpace(p.FiltroBusca))
            {
                DesenharTexto(sb, "F1", 8, MargemEsq, y,
                    $"Filtro Pesquisa: {TruncarTexto(p.FiltroBusca, 60)}", 0.35, 0.35, 0.35);
                y -= 11;
            }

            y -= 3;
            return y;
        }

        private static double DesenharFaixaResumoLimites(StringBuilder sb, ParametrosRelatorioCartaoPdf p, double y)
        {
            double altura = 28;
            double larguraCard = (LarguraUtil - 12) / 4.0;

            DesenharCardResumo(sb, MargemEsq + (larguraCard + 4) * 0, y - altura, larguraCard, altura,
                "LIMITE TOTAL", p.LimiteTotal.ToString("C2", _cultura), 0.10, 0.35, 0.18);

            DesenharCardResumo(sb, MargemEsq + (larguraCard + 4) * 1, y - altura, larguraCard, altura,
                "LIMITE UTILIZADO", p.LimiteUtilizado.ToString("C2", _cultura), 0.72, 0.42, 0.02);

            var corDisp = p.LimiteDisponivel >= 0m ? (0.05, 0.45, 0.15) : (0.75, 0.10, 0.10);
            DesenharCardResumo(sb, MargemEsq + (larguraCard + 4) * 2, y - altura, larguraCard, altura,
                "LIMITE DISPONIVEL", p.LimiteDisponivel.ToString("C2", _cultura), corDisp.Item1, corDisp.Item2, corDisp.Item3);

            DesenharCardResumo(sb, MargemEsq + (larguraCard + 4) * 3, y - altura, larguraCard, altura,
                "TOTAL NO FILTRO", p.TotalFiltro.ToString("C2", _cultura), 0.75, 0.10, 0.10);

            return y - altura - 8;
        }

        private static void DesenharCardResumo(
            StringBuilder sb, double x, double y, double largura, double altura,
            string titulo, string valor, double r, double g, double b)
        {
            DesenharRetanguloPreenchido(sb, x, y, largura, altura, 0.96, 0.97, 0.96);
            DesenharRetanguloBorda(sb, x, y, largura, altura, 0.5, 0.75, 0.80, 0.76);
            DesenharTexto(sb, "F1", 6.8, x + 5, y + altura - 10, titulo, 0.35, 0.35, 0.35);
            DesenharTexto(sb, "F2", 8.8, x + 5, y + 6, valor, r, g, b);
        }

        private static double DesenharCabecalhoTabela(StringBuilder sb, double y)
        {
            DesenharRetanguloPreenchido(sb, MargemEsq, y - 15, LarguraUtil, 16, 0.12, 0.28, 0.18);

            double x = MargemEsq + 2;
            double ty = y - 10.5;

            DesenharTexto(sb, "F2", 7.5, x, ty, "DATA", 1, 1, 1);
            x += 50;
            DesenharTexto(sb, "F2", 7.5, x, ty, "DESCRICAO", 1, 1, 1);
            x += 165;
            DesenharTexto(sb, "F2", 7.5, x, ty, "FAVORECIDO", 1, 1, 1);
            x += 105;
            DesenharTexto(sb, "F2", 7.5, x, ty, "CATEGORIA", 1, 1, 1);

            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 78, ty, "PARC.", 1, 1, 1);
            DesenharTextoDireita(sb, "F2", 7.5, MargemEsq + LarguraUtil - 2, ty, "VALOR", 1, 1, 1);

            return y - 18;
        }

        private static void DesenharLinhaLancamento(StringBuilder sb, LancamentoCartaoGridItem item, double y)
        {
            double ty = y - 9.5;
            double x = MargemEsq + 2;

            DesenharTexto(sb, "F1", 7.5, x, ty, TruncarTexto(item.DataLancamentoFormatada, 10), 0.15, 0.15, 0.15);
            x += 50;

            DesenharTexto(sb, "F1", 7.5, x, ty, TruncarTexto(item.Descricao, 38), 0.08, 0.08, 0.08);
            x += 165;

            DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.NomeFavorecido, 23), 0.28, 0.28, 0.28);
            x += 105;

            DesenharTexto(sb, "F1", 7.2, x, ty, TruncarTexto(item.NomeCategoria, 23), 0.22, 0.22, 0.22);

            DesenharTextoDireita(sb, "F2", 7.2, MargemEsq + LarguraUtil - 78, ty,
                TruncarTexto(item.ParcelaFormatada, 8), 0.45, 0.32, 0.02);

            DesenharTextoDireita(sb, "F2", 7.6, MargemEsq + LarguraUtil - 2, ty,
                TruncarTexto(item.ValorParcelaFormatado, 16), 0.75, 0.10, 0.10);

            DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y - 13, 0.25, 0.88, 0.88, 0.88);
        }

        private static decimal ConverterValorMonetario(string? textoValor)
        {
            if (string.IsNullOrWhiteSpace(textoValor)) return 0m;

            if (decimal.TryParse(textoValor.Trim(), NumberStyles.Currency, _cultura, out decimal valor))
                return valor;

            string limpo = textoValor.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (decimal.TryParse(limpo, NumberStyles.Number, _cultura, out valor))
                return valor;

            return 0m;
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
            var offsets = new List<long> { 0 };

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

            IniciarObj(1);
            Escrever("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            int totalPaginas = conteudosPaginas.Count;
            var kidsIds = new List<int>();
            for (int i = 0; i < totalPaginas; i++)
                kidsIds.Add(5 + (i * 2));

            IniciarObj(2);
            Escrever($"<< /Type /Pages /Kids [{string.Join(" ", kidsIds.Select(id => $"{id} 0 R"))}] /Count {totalPaginas} >>\nendobj\n");

            IniciarObj(3);
            Escrever("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");

            IniciarObj(4);
            Escrever("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");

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