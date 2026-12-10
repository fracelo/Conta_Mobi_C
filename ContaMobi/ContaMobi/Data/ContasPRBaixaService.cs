using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;

namespace ContaMobi.Data
{
    public class ResultadoEstornoBaixa
    {
        public bool LancamentoContaExcluido { get; set; }
        public bool ContaSobraExcluida { get; set; }
        public string? DescricaoContaSobraExcluida { get; set; }
    }

    public static class ContasPRBaixaService
    {
        public static void GarantirColunasBaixa()
        {
            using var db = new AppDbContext();
            var colunasExistentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var conn = db.Database.GetDbConnection();
            bool abriuAqui = conn.State != ConnectionState.Open;
            if (abriuAqui) conn.Open();

            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA table_info('contas_pr');";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string? nome = reader["name"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(nome))
                        colunasExistentes.Add(nome.Trim());
                }
            }
            finally
            {
                if (abriuAqui) conn.Close();
            }

            if (colunasExistentes.Count == 0)
                return;

            if (!colunasExistentes.Contains("acrescimo"))
                db.Database.ExecuteSqlRaw("ALTER TABLE contas_pr ADD COLUMN acrescimo NUMERIC(15, 2) NOT NULL DEFAULT 0.00;");

            if (!colunasExistentes.Contains("desconto"))
                db.Database.ExecuteSqlRaw("ALTER TABLE contas_pr ADD COLUMN desconto NUMERIC(15, 2) NOT NULL DEFAULT 0.00;");

            if (!colunasExistentes.Contains("lancamento_baixa_uuid"))
                db.Database.ExecuteSqlRaw("ALTER TABLE contas_pr ADD COLUMN lancamento_baixa_uuid TEXT NULL;");

            if (!colunasExistentes.Contains("numerodocumento"))
                db.Database.ExecuteSqlRaw("ALTER TABLE contas_pr ADD COLUMN numerodocumento TEXT NULL;");

            if (!colunasExistentes.Contains("conta_sobra_uuid"))
                db.Database.ExecuteSqlRaw("ALTER TABLE contas_pr ADD COLUMN conta_sobra_uuid TEXT NULL;");
        }

        public static ContaPR? ObterContaCompleta(string contasPRUuid)
        {
            GarantirColunasBaixa();
            using var db = new AppDbContext();
            return db.Set<ContaPR>()
                .AsNoTracking()
                .Include(c => c.ContaCorrente)
                .Include(c => c.Categoria)
                .Include(c => c.Entidade)
                .FirstOrDefault(c => c.ContasPRUuid == contasPRUuid);
        }

        public static ContaPR? ObterContaSobraVinculada(string contasPRUuid)
        {
            GarantirColunasBaixa();
            using var db = new AppDbContext();

            var conta = db.Set<ContaPR>()
                .AsNoTracking()
                .FirstOrDefault(c => c.ContasPRUuid == contasPRUuid);

            if (conta == null)
                return null;

            return LocalizarContaSobra(db, conta, asNoTracking: true);
        }

        public static List<ContaCorrente> ObterContasCorrentes()
        {
            using var db = new AppDbContext();
            return db.ContasCorrentes
                .AsNoTracking()
                .Include(c => c.Banco)
                .OrderBy(c => c.Descricao)
                .ToList();
        }

        public static void EfetuarBaixa(
            string contasPRUuid,
            string contaCorrenteUuid,
            DateTime dataBaixa,
            decimal juro,
            decimal multa,
            decimal acrescimo,
            decimal desconto,
            decimal valorPago,
            bool gerarContaSobra,
            decimal valorSobra,
            DateTime? dataVencimentoSobra,
            string usuarioUuid,
            string? categoriaUuid = null,
            string? numeroDocumento = null)
        {
            GarantirColunasBaixa();
            TransferenciaService.GarantirEstruturaTransferencia(usuarioUuid);

            using var db = new AppDbContext();
            using var trans = db.Database.BeginTransaction();

            try
            {
                var conta = db.Set<ContaPR>().FirstOrDefault(c => c.ContasPRUuid == contasPRUuid);
                if (conta == null)
                    throw new InvalidOperationException("Conta não encontrada no banco de dados.");

                string? docEfetivo = string.IsNullOrWhiteSpace(numeroDocumento)
                    ? null
                    : numeroDocumento.Trim();

                if (docEfetivo != null && docEfetivo.Length > 35)
                    docEfetivo = docEfetivo.Substring(0, 35);

                string tipoLancamento = conta.Tipo == "R" ? "C" : "D";
                bool estavaQuitado = conta.EstaQuitado;
                string? contaAntigaUuid = null;
                DateTime? dataAntiga = null;

                // 1. Se a parcela já estava baixada, remove o lançamento antigo da conta corrente
                if (estavaQuitado)
                {
                    var lancamentoAntigo = LocalizarLancamentoBaixa(db, conta, tipoLancamento);

                    if (lancamentoAntigo != null)
                    {
                        contaAntigaUuid = lancamentoAntigo.ContaUuid;
                        dataAntiga = lancamentoAntigo.DataLancamento.Date;
                        db.Set<LancamentoConta>().Remove(lancamentoAntigo);
                    }
                    else
                    {
                        contaAntigaUuid = conta.ContaUuid;
                        dataAntiga = conta.DataPagamento?.Date;
                    }
                }

                string userEfetivo = !string.IsNullOrWhiteSpace(usuarioUuid)
                    ? usuarioUuid
                    : conta.UsuarioUuid;

                string categoriaEfetiva = !string.IsNullOrWhiteSpace(categoriaUuid)
                    ? categoriaUuid
                    : conta.CategoriaUuid;

                DateTime dataMov = dataBaixa.Date;

                // 2. Gera o novo lançamento na Conta Corrente selecionada levando o Número do Documento
                string descLancamento = $"{conta.Descricao} ({conta.NumeroParcela:D2}/{conta.TotalParcelas:D2})";
                if (descLancamento.Length > 150)
                    descLancamento = descLancamento.Substring(0, 150);

                var novoLancamento = new LancamentoConta
                {
                    LancamentoUuid = Guid.NewGuid().ToString(),
                    UsuarioUuid = userEfetivo,
                    ContaUuid = contaCorrenteUuid,
                    CategoriaUuid = categoriaEfetiva,
                    EntidadeUuid = conta.EntidadeUuid,
                    DataLancamento = dataMov,
                    Descricao = descLancamento,
                    NumeroDocumento = docEfetivo,
                    Tipo = tipoLancamento,
                    Valor = Math.Abs(valorPago),
                    Observacao = $"Baixa automática Contas {(conta.Tipo == "P" ? "a Pagar" : "a Receber")} - Parc. {conta.NumeroParcela:D2}/{conta.TotalParcelas:D2}",
                    Conciliado = true,
                    DataConciliacao = dataMov,
                    CriadoEm = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                db.Set<LancamentoConta>().Add(novoLancamento);

                // 3. Atualiza a parcela com os dados da baixa e vincula o UUID do novo lançamento
                conta.ContaUuid = contaCorrenteUuid;
                conta.CategoriaUuid = categoriaEfetiva;
                conta.NumeroDocumento = docEfetivo;
                conta.Juro = juro;
                conta.Multa = multa;
                conta.Acrescimo = acrescimo;
                conta.Desconto = desconto;
                conta.ValorPago = valorPago;
                conta.DataPagamento = dataMov;
                conta.LancamentoBaixaUuid = novoLancamento.LancamentoUuid;
                conta.UpdatedAt = DateTime.UtcNow;

                // 4. Se for pagamento parcial, cria réplica da parcela com o valor da diferença e guarda o vínculo
                if (gerarContaSobra && valorSobra > 0m)
                {
                    string descricaoSobra = $"{conta.Descricao} - SOBRA DA CONTA ORIGINAL (Parc. {conta.NumeroParcela:D2}/{conta.TotalParcelas:D2})";
                    if (descricaoSobra.Length > 150)
                        descricaoSobra = descricaoSobra.Substring(0, 150);

                    var novaContaSobra = new ContaPR
                    {
                        ContasPRUuid = Guid.NewGuid().ToString(),
                        LoteUuid = conta.LoteUuid,
                        Tipo = conta.Tipo,
                        UsuarioUuid = userEfetivo,
                        ContaUuid = contaCorrenteUuid,
                        CategoriaUuid = categoriaEfetiva,
                        EntidadeUuid = conta.EntidadeUuid,
                        Descricao = descricaoSobra,
                        NumeroDocumento = docEfetivo,
                        DataLancamento = DateTime.Today,
                        DataVencimento = (dataVencimentoSobra ?? conta.DataVencimento).Date,
                        ValorBase = valorSobra,
                        ModoParcelamento = conta.ModoParcelamento,
                        NumeroParcela = conta.NumeroParcela,
                        TotalParcelas = conta.TotalParcelas,
                        IntervaloDias = conta.IntervaloDias,
                        Valor = valorSobra,
                        Multa = 0m,
                        Juro = 0m,
                        Acrescimo = 0m,
                        Desconto = 0m,
                        ValorPago = 0m,
                        DataPagamento = null,
                        LancamentoBaixaUuid = null,
                        ContaSobraUuid = null,
                        CriadoEm = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };

                    db.Set<ContaPR>().Add(novaContaSobra);
                    conta.ContaSobraUuid = novaContaSobra.ContasPRUuid;
                }

                db.SaveChanges();

                // 5. Recalcula saldo_contas_correntes na conta atual (e na conta antiga, se houve troca na edição)
                if (estavaQuitado && !string.IsNullOrWhiteSpace(contaAntigaUuid) && dataAntiga.HasValue)
                {
                    if (string.Equals(contaAntigaUuid, contaCorrenteUuid, StringComparison.OrdinalIgnoreCase))
                    {
                        DateTime dataMaisAntiga = dataAntiga.Value < dataMov ? dataAntiga.Value : dataMov;
                        TransferenciaService.RecalcularSaldosDiariosConta(db, contaCorrenteUuid, dataMaisAntiga);
                    }
                    else
                    {
                        TransferenciaService.RecalcularSaldosDiariosConta(db, contaAntigaUuid, dataAntiga.Value);
                        TransferenciaService.RecalcularSaldosDiariosConta(db, contaCorrenteUuid, dataMov);
                    }
                }
                else
                {
                    TransferenciaService.RecalcularSaldosDiariosConta(db, contaCorrenteUuid, dataMov);
                }

                db.SaveChanges();
                trans.Commit();
            }
            catch
            {
                trans.Rollback();
                throw;
            }
        }

        public static ResultadoEstornoBaixa EstornarBaixa(string contasPRUuid)
        {
            GarantirColunasBaixa();

            using var db = new AppDbContext();
            using var trans = db.Database.BeginTransaction();

            try
            {
                var conta = db.Set<ContaPR>().FirstOrDefault(c => c.ContasPRUuid == contasPRUuid);
                if (conta == null)
                    throw new InvalidOperationException("Título não encontrado no banco de dados.");

                if (!conta.EstaQuitado)
                    throw new InvalidOperationException("Este título ainda não foi baixado.");

                var resultado = new ResultadoEstornoBaixa();

                // 1. Verifica se houve conta da diferença (sobra) gerada pela baixa parcial
                var contaSobra = LocalizarContaSobra(db, conta, asNoTracking: false);
                if (contaSobra != null)
                {
                    if (contaSobra.EstaQuitado)
                    {
                        throw new InvalidOperationException(
                            $"A conta da diferença \"{contaSobra.Descricao}\" ({contaSobra.ValorFormatado}) já foi baixada. " +
                            "Estorne primeiro a conta da diferença antes de estornar este título.");
                    }

                    resultado.ContaSobraExcluida = true;
                    resultado.DescricaoContaSobraExcluida = contaSobra.Descricao;
                    db.Set<ContaPR>().Remove(contaSobra);
                }

                // 2. Localiza e exclui o lançamento correspondente na Conta Corrente
                string tipoLancamento = conta.Tipo == "R" ? "C" : "D";
                var lancamentoBaixa = LocalizarLancamentoBaixa(db, conta, tipoLancamento);

                string? contaRecalcularUuid = null;
                DateTime? dataRecalcular = null;

                if (lancamentoBaixa != null)
                {
                    contaRecalcularUuid = lancamentoBaixa.ContaUuid;
                    dataRecalcular = lancamentoBaixa.DataLancamento.Date;
                    db.Set<LancamentoConta>().Remove(lancamentoBaixa);
                    resultado.LancamentoContaExcluido = true;
                }
                else
                {
                    contaRecalcularUuid = conta.ContaUuid;
                    dataRecalcular = conta.DataPagamento?.Date;
                }

                // 3. Reverte o título para o estado em aberto (A Pagar / A Receber)
                conta.DataPagamento = null;
                conta.ValorPago = 0m;
                conta.Juro = 0m;
                conta.Multa = 0m;
                conta.Acrescimo = 0m;
                conta.Desconto = 0m;
                conta.LancamentoBaixaUuid = null;
                conta.ContaSobraUuid = null;
                conta.UpdatedAt = DateTime.UtcNow;

                db.SaveChanges();

                // 4. Recalcula os saldos diários da conta corrente afetada
                if (!string.IsNullOrWhiteSpace(contaRecalcularUuid) && dataRecalcular.HasValue)
                {
                    TransferenciaService.RecalcularSaldosDiariosConta(db, contaRecalcularUuid, dataRecalcular.Value);
                    db.SaveChanges();
                }

                trans.Commit();
                return resultado;
            }
            catch
            {
                trans.Rollback();
                throw;
            }
        }

        private static LancamentoConta? LocalizarLancamentoBaixa(AppDbContext db, ContaPR conta, string tipoLancamento)
        {
            LancamentoConta? lancamento = null;

            if (!string.IsNullOrWhiteSpace(conta.LancamentoBaixaUuid))
            {
                lancamento = db.Set<LancamentoConta>()
                    .FirstOrDefault(l => l.LancamentoUuid == conta.LancamentoBaixaUuid);
            }

            // Fallback para baixas efetuadas antes da coluna lancamento_baixa_uuid existir
            if (lancamento == null && conta.DataPagamento.HasValue && !string.IsNullOrWhiteSpace(conta.ContaUuid))
            {
                DateTime dtBusca = conta.DataPagamento.Value.Date;
                decimal valBusca = Math.Abs(conta.ValorPago);

                lancamento = db.Set<LancamentoConta>()
                    .Where(l => l.ContaUuid == conta.ContaUuid &&
                                l.DataLancamento == dtBusca &&
                                l.Tipo == tipoLancamento &&
                                l.CategoriaUuid == conta.CategoriaUuid &&
                                l.Valor == valBusca)
                    .OrderByDescending(l => l.CriadoEm)
                    .FirstOrDefault();
            }

            return lancamento;
        }

        private static ContaPR? LocalizarContaSobra(AppDbContext db, ContaPR contaOriginal, bool asNoTracking)
        {
            IQueryable<ContaPR> query = asNoTracking
                ? db.Set<ContaPR>().AsNoTracking()
                : db.Set<ContaPR>();

            // 1. Busca direta pelo vínculo gravado na baixa
            if (!string.IsNullOrWhiteSpace(contaOriginal.ContaSobraUuid))
            {
                var vinculada = query.FirstOrDefault(c => c.ContasPRUuid == contaOriginal.ContaSobraUuid);
                if (vinculada != null)
                    return vinculada;
            }

            // 2. Fallback para baixas parciais realizadas antes da coluna conta_sobra_uuid existir
            string sufixoEsperado = $"- SOBRA DA CONTA ORIGINAL (Parc. {contaOriginal.NumeroParcela:D2}/{contaOriginal.TotalParcelas:D2})";

            var candidatas = query
                .Where(c => c.ContasPRUuid != contaOriginal.ContasPRUuid &&
                            c.LoteUuid == contaOriginal.LoteUuid &&
                            c.Tipo == contaOriginal.Tipo &&
                            c.NumeroParcela == contaOriginal.NumeroParcela &&
                            c.TotalParcelas == contaOriginal.TotalParcelas)
                .OrderByDescending(c => c.CriadoEm)
                .ToList();

            return candidatas.FirstOrDefault(c =>
                !string.IsNullOrWhiteSpace(c.Descricao) &&
                (c.Descricao.Contains(sufixoEsperado, StringComparison.OrdinalIgnoreCase) ||
                 c.Descricao.Contains("SOBRA DA CONTA ORIGINAL", StringComparison.OrdinalIgnoreCase)));
        }
    }
}