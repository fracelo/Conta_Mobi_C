using ContaMobi.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ContaMobi.Services
{
    public class ParametrosFaturasPdf
    {
        public string FiltroCartaoNome { get; set; } = "[ TODOS OS CARTOES ]";
        public string FiltroModoNome { get; set; } = "ATUAIS E ATRASADAS";
        public List<FaturaCartaoGridItem> Faturas { get; set; } = new();
    }

    public static class FaturaCartaoPdfService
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

        private sealed class DadosFaturaCompleta
        {
            public FaturaCartaoGridItem ResumoGrid { get; set; } = null!;
            public string MesAnoOrdenacao { get; set; } = string.Empty;
            public decimal TotalFatura { get; set; }
            public decimal TotalPago { get; set; }
            public decimal SaldoFatura { get; set; }
            public List<LancamentoCartaoGridItem> Lancamentos { get; set; } = new();
        }

        public static string GerarFaturasPdf(ParametrosFaturasPdf parametros)
        {
            string pastaTemp = Path.Combine(Path.GetTempPath(), "ContaMobi", "Relatorios");
            Directory.CreateDirectory(pastaTemp);

            LimparTemporariosAntigos(pastaTemp);

            string nomeArquivo = $"FaturasCartao_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
            string caminhoCompleto = Path.Combine(pastaTemp, nomeArquivo);

            var faturasCompletas = CarregarFaturasOrdenadas(parametros.Faturas);
            var paginas = MontarPaginas(faturasCompletas);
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

        private static List<DadosFaturaCompleta> CarregarFaturasOrdenadas(List<FaturaCartaoGridItem> faturasGrid)
        {
            var resultado = new List<DadosFaturaCompleta>();
            if (faturasGrid == null || faturasGrid.Count == 0)
                return resultado;

            var ids = faturasGrid
                .Where(f => !string.IsNullOrWhiteSpace(f.FaturaUuid))
                .Select(f => f.FaturaUuid)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            using var db = new AppDbContext();
            var metadadosDb = db.FaturasCartao
                .AsNoTracking()
                .Where(f => ids.Contains(f.FaturaUuid))
                .Select(f => new
                {
                    f.FaturaUuid,
                    f.CartaoUuid,
                    f.MesAnoFatura,
                    f.TotalFatura,
                    f.TotalPago,
                    f.SaldoFatura
                })
                .ToList()
                .ToDictionary(x => x.FaturaUuid, StringComparer.OrdinalIgnoreCase);

            foreach (var itemGrid in faturasGrid)
            {
                metadadosDb.TryGetValue(itemGrid.FaturaUuid, out var meta);

                var lancamentos = new List<LancamentoCartaoGridItem>();
                if (meta != null && !string.IsNullOrWhiteSpace(meta.CartaoUuid) && !string.IsNullOrWhiteSpace(meta.MesAnoFatura))
                {
                    var mov = CartaoCreditoMovimentoService.ListarLancamentos(meta.CartaoUuid, meta.MesAnoFatura, null);
                    lancamentos = mov.Registros
                        .OrderBy(l => ParseDataPtBr(l.DataLancamentoFormatada))
                        .ThenBy(l => l.Descricao, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                string mesAnoOrd = meta?.MesAnoFatura ?? ConverterCompetenciaParaOrdenacao(itemGrid.CompetenciaFormatada);

                resultado.Add(new DadosFaturaCompleta
                {
                    ResumoGrid = itemGrid,
                    MesAnoOrdenacao = mesAnoOrd,
                    TotalFatura = meta?.TotalFatura ?? ConverterValorMonetario(itemGrid.TotalFaturaFormatado),
                    TotalPago = meta?.TotalPago ?? ConverterValorMonetario(itemGrid.TotalPagoFormatado),
                    SaldoFatura = meta?.SaldoFatura ?? ConverterValorMonetario(itemGrid.SaldoFaturaFormatado),
                    Lancamentos = lancamentos
                });
            }

            // Ordem crescente de competência (data da fatura) e, em empate, por cartão
            return resultado
                .OrderBy(f => f.MesAnoOrdenacao, StringComparer.Ordinal)
                .ThenBy(f => f.ResumoGrid.NomeCartao, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<string> MontarPaginas(List<DadosFaturaCompleta> faturas)
        {
            var paginas = new List<StringBuilder>();

            if (faturas.Count == 0)
            {
                var sbVazio = new StringBuilder();
                paginas.Add(sbVazio);
                DesenharTexto(sbVazio, "F2", 14, MargemEsq, TopoPagina - 14, "FATURA DE CARTAO DE CREDITO", 0.05, 0.35, 0.15);
                DesenharLinhaHorizontal(sbVazio, MargemEsq, MargemEsq + LarguraUtil, TopoPagina - 20, 1.2, 0.05, 0.45, 0.20);
                DesenharTexto(sbVazio, "F1", 9.5, MargemEsq, TopoPagina - 46,
                    "Nenhuma fatura encontrada para os filtros selecionados.", 0.35, 0.35, 0.35);
            }
            else
            {
                for (int idx = 0; idx < faturas.Count; idx++)
                {
                    var fatura = faturas[idx];

                    // Cada fatura inicia sempre em uma nova página
                    var sb = new StringBuilder();
                    paginas.Add(sb);

                    double y = DesenharCabecalhoFatura(sb, fatura, idx + 1, faturas.Count, continuacao: false);
                    y = DesenharCardsResumoFatura(sb, fatura, y);
                    y = DesenharCabecalhoTabelaItens(sb, y);

                    if (fatura.Lancamentos.Count == 0)
                    {
                        DesenharTexto(sb, "F1", 9, MargemEsq + 4, y - 14,
                            "Nenhum lancamento registrado nesta fatura.", 0.35, 0.35, 0.35);
                        y -= 24;
                    }
                    else
                    {
                        foreach (var item in fatura.Lancamentos)
                        {
                            if (y - 16 < LimiteInferior)
                            {
                                sb = new StringBuilder();
                                paginas.Add(sb);
                                y = DesenharCabecalhoFatura(sb, fatura, idx + 1, faturas.Count, continuacao: true);
                                y = DesenharCabecalhoTabelaItens(sb, y);
                            }

                            DesenharLinhaItemFatura(sb, item, y);
                            y -= 14;
                        }
                    }

                    // Box de fechamento da fatura
                    if (y - 58 < LimiteInferior)
                    {
                        sb = new StringBuilder();
                        paginas.Add(sb);
                        y = DesenharCabecalhoFatura(sb, fatura, idx + 1, faturas.Count, continuacao: true);
                    }

                    DesenharQuadroFechamentoFatura(sb, fatura, y - 6);
                }
            }

            // Rodapé com numeração global em todas as páginas
            int totalPaginas = paginas.Count;
            for (int i = 0; i < totalPaginas; i++)
            {
                var paginaSb = paginas[i];
                DesenharLinhaHorizontal(paginaSb, MargemEsq, MargemEsq + LarguraUtil, 34, 0.5, 0.70, 0.70, 0.70);
                DesenharTexto(paginaSb, "F1", 7.5, MargemEsq, 22,
                    $"Conta Mobi - Fatura emitida em {DateTime.Now:dd/MM/yyyy HH:mm}", 0.45, 0.45, 0.45);
                DesenharTextoDireita(paginaSb, "F1", 7.5, MargemEsq + LarguraUtil, 22,
                    $"Pagina {i + 1} de {totalPaginas}", 0.45, 0.45, 0.45);
            }

            return paginas.Select(x => x.ToString()).ToList();
        }

        private static double DesenharCabecalhoFatura(
            StringBuilder sb,
            DadosFaturaCompleta fatura,
            int indiceFatura,
            int totalFaturas,
            bool continuacao)
        {
            double y = TopoPagina;
            var g = fatura.ResumoGrid;

            string titulo = continuacao
                ? "FATURA DE CARTAO DE CREDITO (CONTINUACAO)"
                : "FATURA DE CARTAO DE CREDITO";

            DesenharTexto(sb, "F2", 14, MargemEsq, y - 14, titulo, 0.05, 0.35, 0.15);

            string marcadorDireita = totalFaturas > 1
                ? $"CONTA MOBI  |  FATURA {indiceFatura}/{totalFaturas}"
                : "CONTA MOBI";
            DesenharTextoDireita(sb, "F2", 9.5, MargemEsq + LarguraUtil, y - 12, marcadorDireita, 0.25, 0.25, 0.25);

            y -= 20;
            DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y, 1.2, 0.05, 0.45, 0.20);
            y -= 14;

            string bandeira = string.IsNullOrWhiteSpace(g.NomeBandeira) ? string.Empty : $" ({g.NomeBandeira})";
            DesenharTexto(sb, "F2", 10, MargemEsq, y,
                TruncarTexto($"{g.NomeCartao}{bandeira}", 52), 0.08, 0.08, 0.08);

            string infoCiclo = string.IsNullOrWhiteSpace(g.ClassificacaoCiclo)
                ? $"Competencia: {g.CompetenciaFormatada}"
                : $"Competencia: {g.CompetenciaFormatada}  |  {g.ClassificacaoCiclo.ToUpperInvariant()}";

            DesenharTextoDireita(sb, "F2", 9.5, MargemEsq + LarguraUtil, y, infoCiclo, 0.10, 0.32, 0.18);

            y -= 12;
            return y;
        }

        private static double DesenharCardsResumoFatura(StringBuilder sb, DadosFaturaCompleta fatura, double y)
        {
            var g = fatura.ResumoGrid;

            // Linha 1: Datas e Situação (3 cards)
            double altura1 = 26;
            double larg3 = (LarguraUtil - 8) / 3.0;

            DesenharCardResumo(sb, MargemEsq + (larg3 + 4) * 0, y - altura1, larg3, altura1,
                "DATA DE FECHAMENTO", g.DataFechamentoFormatada ?? "-", 0.15, 0.15, 0.15);

            DesenharCardResumo(sb, MargemEsq + (larg3 + 4) * 1, y - altura1, larg3, altura1,
                "DATA DE VENCIMENTO", g.VencimentoFormatado ?? "-", 0.10, 0.25, 0.55);

            var corSit = ObterCorSituacao(g.SituacaoExibicao);
            DesenharCardResumo(sb, MargemEsq + (larg3 + 4) * 2, y - altura1, larg3, altura1,
                "SITUACAO DA FATURA", (g.SituacaoExibicao ?? "-").ToUpperInvariant(), corSit.r, corSit.g, corSit.b);

            y -= (altura1 + 5);

            // Linha 2: Valores da Fatura (3 cards)
            double altura2 = 28;

            DesenharCardResumo(sb, MargemEsq + (larg3 + 4) * 0, y - altura2, larg3, altura2,
                "VALOR TOTAL DA FATURA", fatura.TotalFatura.ToString("C2", _cultura), 0.12, 0.12, 0.12);

            DesenharCardResumo(sb, MargemEsq + (larg3 + 4) * 1, y - altura2, larg3, altura2,
                "VALOR JA PAGO", fatura.TotalPago.ToString("C2", _cultura), 0.05, 0.45, 0.15);

            var corSaldo = fatura.SaldoFatura > 0m ? (0.75, 0.10, 0.10) : (0.05, 0.45, 0.15);
            DesenharCardResumo(sb, MargemEsq + (larg3 + 4) * 2, y - altura2, larg3, altura2,
                "SALDO A PAGAR", fatura.SaldoFatura.ToString("C2", _cultura), corSaldo.Item1, corSaldo.Item2, corSaldo.Item3);

            return y - altura2 - 10;
        }

        private static (double r, double g, double b) ObterCorSituacao(string? situacao)
        {
            string s = (situacao ?? string.Empty).ToUpperInvariant();
            if (s.Contains("PAGA")) return (0.05, 0.45, 0.15);
            if (s.Contains("ATRAS") || s.Contains("VENC")) return (0.75, 0.10, 0.10);
            if (s.Contains("FECH")) return (0.72, 0.42, 0.02);
            return (0.10, 0.35, 0.65);
        }

        private static void DesenharCardResumo(
            StringBuilder sb, double x, double y, double largura, double altura,
            string titulo, string valor, double r, double g, double b)
        {
            DesenharRetanguloPreenchido(sb, x, y, largura, altura, 0.96, 0.97, 0.96);
            DesenharRetanguloBorda(sb, x, y, largura, altura, 0.5, 0.75, 0.80, 0.76);
            DesenharTexto(sb, "F1", 6.8, x + 6, y + altura - 9.5, titulo, 0.38, 0.38, 0.38);
            DesenharTexto(sb, "F2", 9.0, x + 6, y + 6, valor, r, g, b);
        }

        private static double DesenharCabecalhoTabelaItens(StringBuilder sb, double y)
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

        private static void DesenharLinhaItemFatura(StringBuilder sb, LancamentoCartaoGridItem item, double y)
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
                TruncarTexto(item.ValorParcelaFormatado, 16), 0.15, 0.15, 0.15);

            DesenharLinhaHorizontal(sb, MargemEsq, MargemEsq + LarguraUtil, y - 13, 0.25, 0.88, 0.88, 0.88);
        }

        private static void DesenharQuadroFechamentoFatura(StringBuilder sb, DadosFaturaCompleta fatura, double y)
        {
            var g = fatura.ResumoGrid;
            double alturaBox = 52;

            DesenharRetanguloPreenchido(sb, MargemEsq, y - alturaBox, LarguraUtil, alturaBox, 0.95, 0.97, 0.95);
            DesenharRetanguloBorda(sb, MargemEsq, y - alturaBox, LarguraUtil, alturaBox, 0.7, 0.20, 0.45, 0.25);

            DesenharTexto(sb, "F2", 8.5, MargemEsq + 8, y - 15,
                $"Itens na fatura: {fatura.Lancamentos.Count}", 0.15, 0.15, 0.15);

            DesenharTexto(sb, "F1", 8.0, MargemEsq + 8, y - 29,
                $"Vencimento: {g.VencimentoFormatado}  |  Fechamento: {g.DataFechamentoFormatada}", 0.25, 0.25, 0.25);

            DesenharTexto(sb, "F1", 8.0, MargemEsq + 8, y - 42,
                $"Situacao: {g.SituacaoExibicao}", 0.25, 0.25, 0.25);

            DesenharTextoDireita(sb, "F1", 8.0, MargemEsq + LarguraUtil - 8, y - 14,
                $"Total da Fatura: {fatura.TotalFatura.ToString("C2", _cultura)}", 0.15, 0.15, 0.15);

            DesenharTextoDireita(sb, "F1", 8.0, MargemEsq + LarguraUtil - 8, y - 26,
                $"Ja Pago: {fatura.TotalPago.ToString("C2", _cultura)}", 0.05, 0.45, 0.15);

            var corSaldo = fatura.SaldoFatura > 0m ? (0.75, 0.10, 0.10) : (0.05, 0.45, 0.15);
            DesenharTextoDireita(sb, "F2", 10.5, MargemEsq + LarguraUtil - 8, y - 42,
                $"SALDO A PAGAR: {fatura.SaldoFatura.ToString("C2", _cultura)}", corSaldo.Item1, corSaldo.Item2, corSaldo.Item3);
        }

        private static DateTime ParseDataPtBr(string? texto)
        {
            if (DateTime.TryParseExact((texto ?? string.Empty).Trim(), "dd/MM/yyyy", _cultura, DateTimeStyles.None, out DateTime dt))
                return dt;
            return DateTime.MaxValue;
        }

        private static string ConverterCompetenciaParaOrdenacao(string? competencia)
        {
            if (string.IsNullOrWhiteSpace(competencia)) return "9999-99";
            string s = competencia.Trim();
            if (s.Length >= 7 && s[2] == '/')
                return $"{s.Substring(3, 4)}-{s.Substring(0, 2)}";
            return s;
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