using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ContaMobi.Data
{
    public class PreviaFaturaDestino
    {
        public string MesAnoFatura { get; set; } = string.Empty;
        public DateTime DataFechamento { get; set; }
        public DateTime VencimentoFatura { get; set; }
        public bool FaturaJaExiste { get; set; }
        public string StatusAtual { get; set; } = "NOVA";
        public string DescricaoFormatada
        {
            get
            {
                var cultura = new CultureInfo("pt-BR");
                string mesNome = VencimentoFatura.ToString("MMMM", cultura).ToUpperInvariant();
                string tag = FaturaJaExiste ? StatusAtual : "NOVA FATURA";
                return $"{VencimentoFatura:MM/yyyy} - {mesNome} (Fecha {DataFechamento:dd/MM/yyyy} • Vence {VencimentoFatura:dd/MM/yyyy}) [{tag}]";
            }
        }
    }

    public class LancamentoCartaoEdicaoDados
    {
        public string GrupoParcelamentoUuid { get; set; } = string.Empty;
        public string CartaoUuid { get; set; } = string.Empty;
        public string CategoriaUuid { get; set; } = string.Empty;
        public string? EntidadeUuid { get; set; }
        public DateTime DataLancamento { get; set; } = DateTime.Today;
        public string Descricao { get; set; } = string.Empty;
        public decimal ValorTotal { get; set; }
        public int NrParcelas { get; set; } = 1;
        public string? Observacao { get; set; }
        public bool PodeEditar { get; set; } = true;
    }

    public class LancamentoCartaoGridItem
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        public string LancamentoCartaoUuid { get; set; } = string.Empty;
        public string GrupoParcelamentoUuid { get; set; } = string.Empty;
        public string CartaoUuid { get; set; } = string.Empty;
        public string FaturaUuid { get; set; } = string.Empty;

        public DateTime DataLancamento { get; set; }
        public string NomeCartao { get; set; } = string.Empty;
        public string CorCartaoHex { get; set; } = "#008552";
        public string MesAnoFatura { get; set; } = string.Empty;
        public string CompetenciaFatura { get; set; } = string.Empty;
        public string StatusFatura { get; set; } = "ABERTA";
        public string StatusFaturaCor { get; set; } = "#3399FF";
        public string Descricao { get; set; } = string.Empty;
        public string NomeCategoria { get; set; } = "-";
        public string NomeFavorecido { get; set; } = "-";
        public int ParcelaAtual { get; set; } = 1;
        public int NrParcelas { get; set; } = 1;
        public decimal ValorParcela { get; set; }
        public string? Observacao { get; set; }
        public bool PodeEditar { get; set; } = true;
        public bool PodeExcluir { get; set; } = true;

        public string DataLancamentoFormatada => DataLancamento.ToString("dd/MM/yyyy");
        public string ParcelaFormatada => $"{ParcelaAtual:D2}/{NrParcelas:D2}";
        public bool EhParcelado => NrParcelas > 1;
        public string ValorParcelaFormatado => ValorParcela.ToString("C2", _cultura);
    }

    public class ResumoLancamentosCartao
    {
        public decimal TotalLimiteGeral { get; set; }
        public decimal TotalLimiteUtilizado { get; set; }
        public decimal TotalLimiteDisponivel { get; set; }
        public decimal TotalLancadoFiltro { get; set; }
        public int QuantidadeRegistros { get; set; }
        public List<LancamentoCartaoGridItem> Registros { get; set; } = new();
    }

    public static class CartaoCreditoMovimentoService
    {
        public static List<CartaoCredito> ListarCartoesAtivos()
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            return db.CartoesCredito
                .AsNoTracking()
                .Include(c => c.Bandeira)
                .Where(c => c.Ativo)
                .OrderBy(c => c.Descricao)
                .ToList();
        }

        public static List<CartaoCredito> ListarTodosCartoes()
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            return db.CartoesCredito
                .AsNoTracking()
                .Include(c => c.Bandeira)
                .OrderByDescending(c => c.Ativo)
                .ThenBy(c => c.Descricao)
                .ToList();
        }

        public static List<Categoria> ListarCategoriasDespesa()
        {
            using var db = new AppDbContext();
            var despesas = db.Categorias
                .AsNoTracking()
                .Include(c => c.CategoriaPai)
                .Where(c => c.Tipo == "D" && c.AceitaLancamento)
                .OrderBy(c => c.Nivel)
                .ThenBy(c => c.Descricao)
                .ToList();

            if (despesas.Count == 0)
            {
                despesas = db.Categorias
                    .AsNoTracking()
                    .Include(c => c.CategoriaPai)
                    .Where(c => c.Tipo == "D")
                    .OrderBy(c => c.Nivel)
                    .ThenBy(c => c.Descricao)
                    .ToList();
            }

            return despesas;
        }

        public static List<Entidade> ListarEntidades()
        {
            using var db = new AppDbContext();
            return db.Entidades
                .AsNoTracking()
                .OrderBy(e => e.NomeRazao)
                .ToList();
        }

        /// <summary>
        /// Fecha automaticamente faturas cuja data de fechamento já passou e possuem saldo lançado.
        /// </summary>
        public static void AtualizarStatusFaturasFechadas(AppDbContext db, string? cartaoUuid = null)
        {
            DateTime hoje = DateTime.Today;

            var query = db.FaturasCartao.Where(f => f.StatusFatura == "ABERTA" && f.DataFechamento < hoje);
            if (!string.IsNullOrWhiteSpace(cartaoUuid))
            {
                query = query.Where(f => f.CartaoUuid == cartaoUuid);
            }

            var faturasParaFechar = query.ToList();
            if (faturasParaFechar.Count == 0)
                return;

            foreach (var fatura in faturasParaFechar)
            {
                if (fatura.TotalFatura > 0m && fatura.SaldoFatura > 0m)
                {
                    fatura.StatusFatura = "FECHADA";
                    fatura.UpdatedAt = DateTime.UtcNow;
                }
            }

            db.SaveChanges();
        }

        /// <summary>
        /// Carrega os dados consolidados da compra (grupo de parcelamento) para edição.
        /// </summary>
        public static LancamentoCartaoEdicaoDados ObterDadosEdicaoPorLancamento(string lancamentoCartaoUuid)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();

            var alvo = db.LancamentosCartao
                .AsNoTracking()
                .FirstOrDefault(l => l.LancamentoCartaoUuid == lancamentoCartaoUuid)
                ?? throw new InvalidOperationException("Lançamento não encontrado.");

            var itensGrupo = db.LancamentosCartao
                .AsNoTracking()
                .Include(l => l.FaturaCartao)
                .Where(l => l.GrupoParcelamentoUuid == alvo.GrupoParcelamentoUuid)
                .OrderBy(l => l.ParcelaAtual)
                .ToList();

            var primeiro = itensGrupo.First();
            bool possuiFaturaPaga = itensGrupo.Any(i =>
                i.FaturaCartao != null &&
                (i.FaturaCartao.TotalPago > 0m || i.FaturaCartao.StatusFatura == "PAGA" || i.FaturaCartao.StatusFatura == "PARCIAL"));

            return new LancamentoCartaoEdicaoDados
            {
                GrupoParcelamentoUuid = primeiro.GrupoParcelamentoUuid,
                CartaoUuid = primeiro.CartaoUuid,
                CategoriaUuid = primeiro.CategoriaUuid,
                EntidadeUuid = primeiro.EntidadeUuid,
                DataLancamento = primeiro.DataLancamento,
                Descricao = primeiro.Descricao,
                ValorTotal = itensGrupo.Sum(i => i.ValorParcela),
                NrParcelas = Math.Max(1, itensGrupo.Count),
                Observacao = primeiro.Observacao,
                PodeEditar = !possuiFaturaPaga
            };
        }

        /// <summary>
        /// Calcula a competência (YYYY-MM), data de fechamento e data de vencimento de uma compra
        /// conforme os dias de fechamento/vencimento do cartão, pulando faturas já fechadas ou pagas.
        /// </summary>
        public static PreviaFaturaDestino SimularPrimeiraFaturaDestino(string cartaoUuid, DateTime dataCompra)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            AtualizarStatusFaturasFechadas(db, cartaoUuid);

            var cartao = db.CartoesCredito.AsNoTracking().FirstOrDefault(c => c.CartaoUuid == cartaoUuid)
                ?? throw new InvalidOperationException("Cartão de crédito não encontrado.");

            var (anoVenc, mesVenc, dataFechamento, dataVencimento) = CalcularCicloInicial(cartao, dataCompra.Date);

            int tentativas = 0;
            FaturaCartao? faturaExistente = null;

            while (tentativas < 24)
            {
                string mesAno = $"{anoVenc:D4}-{mesVenc:D2}";
                faturaExistente = db.FaturasCartao
                    .AsNoTracking()
                    .FirstOrDefault(f => f.CartaoUuid == cartaoUuid && f.MesAnoFatura == mesAno);

                bool bloqueada = faturaExistente != null &&
                                 !string.Equals(faturaExistente.StatusFatura, "ABERTA", StringComparison.OrdinalIgnoreCase);

                if (!bloqueada)
                {
                    return new PreviaFaturaDestino
                    {
                        MesAnoFatura = mesAno,
                        DataFechamento = faturaExistente?.DataFechamento ?? dataFechamento,
                        VencimentoFatura = faturaExistente?.VencimentoFatura ?? dataVencimento,
                        FaturaJaExiste = faturaExistente != null,
                        StatusAtual = faturaExistente?.StatusFatura ?? "NOVA"
                    };
                }

                (anoVenc, mesVenc, dataFechamento, dataVencimento) = AvancarUmCiclo(cartao, anoVenc, mesVenc);
                tentativas++;
            }

            string fallbackMesAno = $"{anoVenc:D4}-{mesVenc:D2}";
            return new PreviaFaturaDestino
            {
                MesAnoFatura = fallbackMesAno,
                DataFechamento = dataFechamento,
                VencimentoFatura = dataVencimento,
                FaturaJaExiste = false,
                StatusAtual = "NOVA"
            };
        }

        /// <summary>
        /// Registra uma despesa no cartão (à vista ou parcelada):
        /// - Baixa o valor total do limite disponível imediatamente;
        /// - Lança a 1ª parcela na fatura aberta (ou na próxima se fechada) e as demais nas faturas seguintes;
        /// - Cria automaticamente qualquer fatura que ainda não exista.
        /// </summary>
        public static void SalvarCompraCartao(
            string usuarioUuid,
            string cartaoUuid,
            string categoriaUuid,
            string? entidadeUuid,
            DateTime dataLancamento,
            string descricao,
            decimal valorTotal,
            int nrParcelas,
            string? observacao)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();
            ValidarDadosCompra(cartaoUuid, categoriaUuid, descricao, valorTotal);
            nrParcelas = Math.Clamp(nrParcelas, 1, 60);

            using var db = new AppDbContext();
            using var tx = db.Database.BeginTransaction();

            try
            {
                AtualizarStatusFaturasFechadas(db, cartaoUuid);

                var cartao = db.CartoesCredito.FirstOrDefault(c => c.CartaoUuid == cartaoUuid)
                    ?? throw new InvalidOperationException("Cartão de crédito não encontrado.");

                if (!cartao.Ativo)
                    throw new InvalidOperationException("Este cartão está inativo e não aceita novos lançamentos.");

                string userId = !string.IsNullOrWhiteSpace(usuarioUuid)
                    ? usuarioUuid
                    : cartao.UsuarioUuid;

                InserirParcelasDaCompra(
                    db,
                    userId,
                    cartao,
                    categoriaUuid,
                    entidadeUuid,
                    Guid.NewGuid().ToString(),
                    dataLancamento,
                    descricao,
                    valorTotal,
                    nrParcelas,
                    observacao);

                db.SaveChanges();
                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        /// <summary>
        /// Atualiza uma compra existente (à vista ou parcelada) dentro de uma única transação:
        /// estorna as parcelas antigas e o limite anterior, depois grava as novas parcelas e desconta o novo valor.
        /// </summary>
        public static void AtualizarCompraCartao(
            string grupoParcelamentoUuid,
            string usuarioUuid,
            string cartaoUuid,
            string categoriaUuid,
            string? entidadeUuid,
            DateTime dataLancamento,
            string descricao,
            decimal valorTotal,
            int nrParcelas,
            string? observacao)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();
            ValidarDadosCompra(cartaoUuid, categoriaUuid, descricao, valorTotal);
            nrParcelas = Math.Clamp(nrParcelas, 1, 60);

            using var db = new AppDbContext();
            using var tx = db.Database.BeginTransaction();

            try
            {
                var itensAntigos = db.LancamentosCartao
                    .Where(l => l.GrupoParcelamentoUuid == grupoParcelamentoUuid)
                    .ToList();

                if (itensAntigos.Count == 0)
                    throw new InvalidOperationException("Lançamento original não encontrado para edição.");

                var faturaIdsAntigas = itensAntigos.Select(i => i.FaturaUuid).Distinct().ToList();
                var faturasAntigas = db.FaturasCartao
                    .Where(f => faturaIdsAntigas.Contains(f.FaturaUuid))
                    .ToDictionary(f => f.FaturaUuid);

                if (faturasAntigas.Values.Any(f => f.TotalPago > 0m || f.StatusFatura == "PAGA" || f.StatusFatura == "PARCIAL"))
                {
                    throw new InvalidOperationException(
                        "Não é possível editar este lançamento porque uma ou mais faturas vinculadas já possuem pagamento registrado.");
                }

                DateTime agoraUtc = DateTime.UtcNow;
                decimal valorEstornoAntigo = itensAntigos.Sum(i => i.ValorParcela);
                string cartaoAntigoUuid = itensAntigos.First().CartaoUuid;

                foreach (var item in itensAntigos)
                {
                    if (faturasAntigas.TryGetValue(item.FaturaUuid, out var fat))
                    {
                        fat.TotalFatura = Math.Max(0m, fat.TotalFatura - item.ValorParcela);
                        fat.SaldoFatura = Math.Max(0m, fat.TotalFatura - fat.TotalPago);
                        fat.UpdatedAt = agoraUtc;
                    }
                }

                db.LancamentosCartao.RemoveRange(itensAntigos);

                var cartaoAntigo = db.CartoesCredito.FirstOrDefault(c => c.CartaoUuid == cartaoAntigoUuid);
                if (cartaoAntigo != null)
                {
                    cartaoAntigo.LimiteAtual = Math.Min(cartaoAntigo.LimiteTotal, cartaoAntigo.LimiteAtual + valorEstornoAntigo);
                    cartaoAntigo.UpdatedAt = agoraUtc;
                }

                db.SaveChanges();

                AtualizarStatusFaturasFechadas(db, cartaoUuid);

                var cartaoDestino = (cartaoAntigo != null && string.Equals(cartaoAntigo.CartaoUuid, cartaoUuid, StringComparison.OrdinalIgnoreCase))
                    ? cartaoAntigo
                    : db.CartoesCredito.FirstOrDefault(c => c.CartaoUuid == cartaoUuid);

                if (cartaoDestino == null)
                    throw new InvalidOperationException("Cartão de crédito selecionado não encontrado.");

                if (!cartaoDestino.Ativo && !string.Equals(cartaoDestino.CartaoUuid, cartaoAntigoUuid, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("O cartão selecionado está inativo e não aceita novos lançamentos.");

                string userId = !string.IsNullOrWhiteSpace(usuarioUuid)
                    ? usuarioUuid
                    : cartaoDestino.UsuarioUuid;

                InserirParcelasDaCompra(
                    db,
                    userId,
                    cartaoDestino,
                    categoriaUuid,
                    entidadeUuid,
                    grupoParcelamentoUuid,
                    dataLancamento,
                    descricao,
                    valorTotal,
                    nrParcelas,
                    observacao);

                db.SaveChanges();
                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        /// <summary>
        /// Exclui um lançamento (ou todo o grupo de parcelas, se for parcelado),
        /// estornando o valor nas faturas e devolvendo o limite ao cartão.
        /// </summary>
        public static void ExcluirLancamentoOuGrupo(string lancamentoCartaoUuid)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            using var tx = db.Database.BeginTransaction();

            try
            {
                var alvo = db.LancamentosCartao.FirstOrDefault(l => l.LancamentoCartaoUuid == lancamentoCartaoUuid);
                if (alvo == null)
                    return;

                var itensDoGrupo = db.LancamentosCartao
                    .Where(l => l.GrupoParcelamentoUuid == alvo.GrupoParcelamentoUuid)
                    .ToList();

                var faturaIds = itensDoGrupo.Select(i => i.FaturaUuid).Distinct().ToList();
                var faturasAfetadas = db.FaturasCartao
                    .Where(f => faturaIds.Contains(f.FaturaUuid))
                    .ToDictionary(f => f.FaturaUuid);

                if (faturasAfetadas.Values.Any(f => f.TotalPago > 0m || f.StatusFatura == "PAGA" || f.StatusFatura == "PARCIAL"))
                {
                    throw new InvalidOperationException(
                        "Não é possível excluir este lançamento porque uma ou mais faturas vinculadas já possuem pagamento registrado.");
                }

                decimal valorTotalEstornar = itensDoGrupo.Sum(i => i.ValorParcela);
                DateTime agoraUtc = DateTime.UtcNow;

                foreach (var item in itensDoGrupo)
                {
                    if (faturasAfetadas.TryGetValue(item.FaturaUuid, out var fat))
                    {
                        fat.TotalFatura = Math.Max(0m, fat.TotalFatura - item.ValorParcela);
                        fat.SaldoFatura = Math.Max(0m, fat.TotalFatura - fat.TotalPago);
                        fat.UpdatedAt = agoraUtc;
                    }
                }

                db.LancamentosCartao.RemoveRange(itensDoGrupo);

                var cartao = db.CartoesCredito.FirstOrDefault(c => c.CartaoUuid == alvo.CartaoUuid);
                if (cartao != null)
                {
                    cartao.LimiteAtual = Math.Min(cartao.LimiteTotal, cartao.LimiteAtual + valorTotalEstornar);
                    cartao.UpdatedAt = agoraUtc;
                }

                db.SaveChanges();
                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static ResumoLancamentosCartao ListarLancamentos(
            string? cartaoUuid = null,
            string? mesAnoFatura = null,
            string? termoBusca = null)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            AtualizarStatusFaturasFechadas(db, cartaoUuid);

            var cartoesAtivos = db.CartoesCredito
                .AsNoTracking()
                .Where(c => c.Ativo && (string.IsNullOrWhiteSpace(cartaoUuid) || c.CartaoUuid == cartaoUuid))
                .ToList();

            var query = db.LancamentosCartao
                .AsNoTracking()
                .Include(l => l.CartaoCredito)
                .Include(l => l.FaturaCartao)
                .Include(l => l.Categoria)
                .Include(l => l.Entidade)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(cartaoUuid))
            {
                query = query.Where(l => l.CartaoUuid == cartaoUuid);
            }

            if (!string.IsNullOrWhiteSpace(mesAnoFatura))
            {
                query = query.Where(l => l.FaturaCartao != null && l.FaturaCartao.MesAnoFatura == mesAnoFatura);
            }

            var listaBruta = query
                .OrderByDescending(l => l.DataLancamento)
                .ThenByDescending(l => l.CriadoEm)
                .ToList();

            if (!string.IsNullOrWhiteSpace(termoBusca))
            {
                string termo = termoBusca.Trim().ToLowerInvariant();
                listaBruta = listaBruta.Where(l =>
                    l.Descricao.ToLowerInvariant().Contains(termo) ||
                    (l.Categoria != null && l.Categoria.Descricao.ToLowerInvariant().Contains(termo)) ||
                    (l.Entidade != null && l.Entidade.NomeRazao.ToLowerInvariant().Contains(termo)) ||
                    (l.CartaoCredito != null && l.CartaoCredito.Descricao.ToLowerInvariant().Contains(termo)) ||
                    (!string.IsNullOrWhiteSpace(l.Observacao) && l.Observacao.ToLowerInvariant().Contains(termo)))
                    .ToList();
            }

            // Identifica grupos de parcelamento que possuam ao menos uma fatura já paga/parcial
            var gruposExibidos = listaBruta.Select(l => l.GrupoParcelamentoUuid).Distinct().ToList();
            var gruposBloqueados = new HashSet<string>(
                db.LancamentosCartao
                    .AsNoTracking()
                    .Include(l => l.FaturaCartao)
                    .Where(l => gruposExibidos.Contains(l.GrupoParcelamentoUuid) &&
                                l.FaturaCartao != null &&
                                (l.FaturaCartao.TotalPago > 0m || l.FaturaCartao.StatusFatura == "PAGA" || l.FaturaCartao.StatusFatura == "PARCIAL"))
                    .Select(l => l.GrupoParcelamentoUuid)
                    .Distinct()
                    .ToList());

            var registros = listaBruta.Select(l =>
            {
                var fat = l.FaturaCartao;
                bool bloqueado = gruposBloqueados.Contains(l.GrupoParcelamentoUuid);

                return new LancamentoCartaoGridItem
                {
                    LancamentoCartaoUuid = l.LancamentoCartaoUuid,
                    GrupoParcelamentoUuid = l.GrupoParcelamentoUuid,
                    CartaoUuid = l.CartaoUuid,
                    FaturaUuid = l.FaturaUuid,
                    DataLancamento = l.DataLancamento,
                    NomeCartao = l.CartaoCredito?.NomeExibicao ?? "-",
                    CorCartaoHex = l.CartaoCredito?.CorHex ?? "#008552",
                    MesAnoFatura = fat?.MesAnoFatura ?? "-",
                    CompetenciaFatura = fat != null
                        ? $"{FormatarCompetenciaExibicao(fat.MesAnoFatura)} (Venc. {fat.VencimentoFatura:dd/MM})"
                        : "-",
                    StatusFatura = fat?.StatusFatura ?? "ABERTA",
                    StatusFaturaCor = fat?.StatusCor ?? "#3399FF",
                    Descricao = l.Descricao,
                    NomeCategoria = l.Categoria?.Descricao ?? "-",
                    NomeFavorecido = l.Entidade?.NomeRazao ?? "-",
                    ParcelaAtual = l.ParcelaAtual,
                    NrParcelas = l.NrParcelas,
                    ValorParcela = l.ValorParcela,
                    Observacao = l.Observacao,
                    PodeEditar = !bloqueado,
                    PodeExcluir = !bloqueado
                };
            }).ToList();

            return new ResumoLancamentosCartao
            {
                TotalLimiteGeral = cartoesAtivos.Sum(c => c.LimiteTotal),
                TotalLimiteUtilizado = cartoesAtivos.Sum(c => c.LimiteUtilizado),
                TotalLimiteDisponivel = cartoesAtivos.Sum(c => c.LimiteAtual),
                TotalLancadoFiltro = registros.Sum(r => r.ValorParcela),
                QuantidadeRegistros = registros.Count,
                Registros = registros
            };
        }

        public static List<string> ListarCompetenciasExistentes(string? cartaoUuid = null)
        {
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            using var db = new AppDbContext();
            var query = db.FaturasCartao.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(cartaoUuid))
            {
                query = query.Where(f => f.CartaoUuid == cartaoUuid);
            }

            return query
                .Select(f => f.MesAnoFatura)
                .Distinct()
                .OrderByDescending(m => m)
                .ToList();
        }

        // =====================================================================
        // HELPERS INTERNOS
        // =====================================================================

        private static string FormatarCompetenciaExibicao(string? mesAno)
        {
            if (string.IsNullOrWhiteSpace(mesAno))
                return "-";

            if (DateTime.TryParseExact(mesAno + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                return dt.ToString("MM/yyyy", CultureInfo.InvariantCulture);

            string[] partes = mesAno.Split('-', '/');
            if (partes.Length == 2 && partes[0].Length == 4)
                return $"{partes[1]}/{partes[0]}";

            return mesAno.Replace('-', '/');
        }

        private static void ValidarDadosCompra(string cartaoUuid, string categoriaUuid, string descricao, decimal valorTotal)
        {
            if (string.IsNullOrWhiteSpace(cartaoUuid))
                throw new InvalidOperationException("Selecione um cartão de crédito.");

            if (string.IsNullOrWhiteSpace(categoriaUuid))
                throw new InvalidOperationException("Selecione uma categoria de despesa.");

            if (string.IsNullOrWhiteSpace(descricao))
                throw new InvalidOperationException("Informe a descrição da compra.");

            if (valorTotal <= 0m)
                throw new InvalidOperationException("O valor total da compra deve ser maior que zero.");
        }

        private static void InserirParcelasDaCompra(
            AppDbContext db,
            string userId,
            CartaoCredito cartao,
            string categoriaUuid,
            string? entidadeUuid,
            string grupoParcelamentoUuid,
            DateTime dataLancamento,
            string descricao,
            decimal valorTotal,
            int nrParcelas,
            string? observacao)
        {
            var (anoVenc, mesVenc, dataFechamento, dataVencimento) = CalcularCicloInicial(cartao, dataLancamento.Date);

            int pulos = 0;
            while (pulos < 24)
            {
                string mesAnoCheck = $"{anoVenc:D4}-{mesVenc:D2}";
                var fatCheck = db.FaturasCartao.FirstOrDefault(f => f.CartaoUuid == cartao.CartaoUuid && f.MesAnoFatura == mesAnoCheck);
                if (fatCheck == null || string.Equals(fatCheck.StatusFatura, "ABERTA", StringComparison.OrdinalIgnoreCase))
                    break;

                (anoVenc, mesVenc, dataFechamento, dataVencimento) = AvancarUmCiclo(cartao, anoVenc, mesVenc);
                pulos++;
            }

            decimal valorBaseParcela = Math.Round(valorTotal / nrParcelas, 2, MidpointRounding.AwayFromZero);
            decimal somaBase = valorBaseParcela * nrParcelas;
            decimal diferencaCentavos = valorTotal - somaBase;

            DateTime agoraUtc = DateTime.UtcNow;
            string descLimpa = descricao.Trim();
            string? obsLimpa = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();

            for (int parcela = 1; parcela <= nrParcelas; parcela++)
            {
                if (parcela > 1)
                {
                    (anoVenc, mesVenc, dataFechamento, dataVencimento) = AvancarUmCiclo(cartao, anoVenc, mesVenc);
                }

                string mesAnoFatura = $"{anoVenc:D4}-{mesVenc:D2}";
                var fatura = ObterOuCriarFatura(db, userId, cartao, mesAnoFatura, dataFechamento, dataVencimento);

                decimal valorEstaParcela = parcela == 1
                    ? valorBaseParcela + diferencaCentavos
                    : valorBaseParcela;

                var lancamento = new LancamentoCartao
                {
                    LancamentoCartaoUuid = Guid.NewGuid().ToString(),
                    UsuarioUuid = userId,
                    CartaoUuid = cartao.CartaoUuid,
                    FaturaUuid = fatura.FaturaUuid,
                    CategoriaUuid = categoriaUuid,
                    EntidadeUuid = string.IsNullOrWhiteSpace(entidadeUuid) ? null : entidadeUuid,
                    GrupoParcelamentoUuid = grupoParcelamentoUuid,
                    DataLancamento = dataLancamento.Date,
                    Descricao = descLimpa,
                    ValorParcela = valorEstaParcela,
                    NrParcelas = nrParcelas,
                    ParcelaAtual = parcela,
                    Observacao = obsLimpa,
                    CriadoEm = agoraUtc,
                    UpdatedAt = agoraUtc
                };

                db.LancamentosCartao.Add(lancamento);

                fatura.TotalFatura += valorEstaParcela;
                fatura.SaldoFatura = Math.Max(0m, fatura.TotalFatura - fatura.TotalPago);
                fatura.UpdatedAt = agoraUtc;
            }

            cartao.LimiteAtual -= valorTotal;
            cartao.UpdatedAt = agoraUtc;
        }

        private static FaturaCartao ObterOuCriarFatura(
            AppDbContext db,
            string usuarioUuid,
            CartaoCredito cartao,
            string mesAnoFatura,
            DateTime dataFechamento,
            DateTime dataVencimento)
        {
            var existente = db.FaturasCartao
                .FirstOrDefault(f => f.CartaoUuid == cartao.CartaoUuid && f.MesAnoFatura == mesAnoFatura);

            if (existente != null)
                return existente;

            DateTime agoraUtc = DateTime.UtcNow;
            var nova = new FaturaCartao
            {
                FaturaUuid = Guid.NewGuid().ToString(),
                UsuarioUuid = usuarioUuid,
                CartaoUuid = cartao.CartaoUuid,
                MesAnoFatura = mesAnoFatura,
                DataFechamento = dataFechamento.Date,
                VencimentoFatura = dataVencimento.Date,
                TotalFatura = 0.00m,
                TotalPago = 0.00m,
                SaldoFatura = 0.00m,
                StatusFatura = "ABERTA",
                CriadoEm = agoraUtc,
                UpdatedAt = agoraUtc
            };

            db.FaturasCartao.Add(nova);
            return nova;
        }

        private static (int anoVenc, int mesVenc, DateTime dataFechamento, DateTime dataVencimento) CalcularCicloInicial(
            CartaoCredito cartao,
            DateTime dataCompra)
        {
            int anoFech = dataCompra.Year;
            int mesFech = dataCompra.Month;

            DateTime fechamentoMesCompra = CriarDataSegura(anoFech, mesFech, cartao.DiaFechamento);

            if (dataCompra.Date > fechamentoMesCompra.Date)
            {
                DateTime proximo = new DateTime(anoFech, mesFech, 1).AddMonths(1);
                anoFech = proximo.Year;
                mesFech = proximo.Month;
                fechamentoMesCompra = CriarDataSegura(anoFech, mesFech, cartao.DiaFechamento);
            }

            DateTime baseVencimento = cartao.DiaVencimento <= cartao.DiaFechamento
                ? new DateTime(anoFech, mesFech, 1).AddMonths(1)
                : new DateTime(anoFech, mesFech, 1);

            DateTime dataVenc = CriarDataSegura(baseVencimento.Year, baseVencimento.Month, cartao.DiaVencimento);

            return (baseVencimento.Year, baseVencimento.Month, fechamentoMesCompra, dataVenc);
        }

        private static (int anoVenc, int mesVenc, DateTime dataFechamento, DateTime dataVencimento) AvancarUmCiclo(
            CartaoCredito cartao,
            int anoVencAtual,
            int mesVencAtual)
        {
            DateTime proxVencRef = new DateTime(anoVencAtual, mesVencAtual, 1).AddMonths(1);
            DateTime dataVenc = CriarDataSegura(proxVencRef.Year, proxVencRef.Month, cartao.DiaVencimento);

            DateTime fechRef = cartao.DiaVencimento <= cartao.DiaFechamento
                ? proxVencRef.AddMonths(-1)
                : proxVencRef;

            DateTime dataFech = CriarDataSegura(fechRef.Year, fechRef.Month, cartao.DiaFechamento);

            return (proxVencRef.Year, proxVencRef.Month, dataFech, dataVenc);
        }

        private static DateTime CriarDataSegura(int ano, int mes, int diaDesejado)
        {
            int ultimoDia = DateTime.DaysInMonth(ano, mes);
            int dia = Math.Clamp(diaDesejado, 1, ultimoDia);
            return new DateTime(ano, mes, dia);
        }
    }
}