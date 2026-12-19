using ContaMobi.Data;
using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ContaMobi.Services
{
    public class ResumoPedidosVenda
    {
        public List<PedidoVenda> Registros { get; set; } = new();
        public decimal TotalBruto { get; set; }
        public decimal TotalDescontos { get; set; }
        public decimal TotalAcrescimos { get; set; }
        public decimal TotalLiquido { get; set; }
    }

    public static class PedidoVendaService
    {
        public static void GarantirTabelasPedidosVenda()
        {
            ProdutoService.GarantirTabelasProdutos();
            using var db = new AppDbContext();
            db.GarantirColunasAtualizadas();

            db.Database.ExecuteSqlRaw(@"
                CREATE TABLE IF NOT EXISTS pedidos_venda (
                    pedidovendauuid TEXT PRIMARY KEY NOT NULL,
                    usuariouuid TEXT NOT NULL,
                    nr_pedido_externo TEXT NULL,
                    data_emissao TEXT NOT NULL,
                    entidadeuuid TEXT NULL,
                    intermediariouuid TEXT NULL,
                    descricao TEXT NOT NULL,
                    total_venda NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                    total_descontos NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                    total_acrescimos NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                    valor_liquido NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                    prazo_pagamento_dias INTEGER NOT NULL DEFAULT 0,
                    categoriauuid TEXT NULL,
                    contauuid TEXT NULL,
                    contaspruuid TEXT NULL,
                    criado_em TEXT NULL,
                    updated_at TEXT NULL
                );");

            if (!ColunaExiste(db, "pedidos_venda", "nr_pedido_externo"))
            {
                db.Database.ExecuteSqlRaw("ALTER TABLE pedidos_venda ADD COLUMN nr_pedido_externo TEXT NULL;");
            }

            db.Database.ExecuteSqlRaw(@"
                CREATE INDEX IF NOT EXISTS idx_pedidos_venda_nr_externo
                ON pedidos_venda (nr_pedido_externo);");
        }

        private static bool ColunaExiste(AppDbContext db, string tabela, string coluna)
        {
            var conn = db.Database.GetDbConnection();
            bool abriuAqui = conn.State != System.Data.ConnectionState.Open;
            if (abriuAqui) conn.Open();

            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"PRAGMA table_info(\"{tabela}\");";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string nome = reader["name"]?.ToString() ?? string.Empty;
                    if (string.Equals(nome, coluna, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            finally
            {
                if (abriuAqui) conn.Close();
            }
        }

        // =====================================================================
        // CÁLCULOS DE ITEM E RODAPÉ DO PEDIDO
        // =====================================================================

        public static decimal CalcularLiquidoItem(decimal valorVenda, decimal quantidade, decimal descontos, decimal acrescimos)
        {
            decimal qtd = quantidade <= 0m ? 1m : quantidade;
            decimal bruto = valorVenda * qtd;
            decimal liq = bruto - descontos + acrescimos;
            return Math.Max(0m, Math.Round(liq, 2, MidpointRounding.AwayFromZero));
        }

        public static void RecalcularTotaisPedido(PedidoVenda pedido, IEnumerable<PedidoVendaItem> itens)
        {
            decimal totalVenda = 0m;
            decimal totalDescontos = 0m;
            decimal totalAcrescimos = 0m;
            decimal totalLiquido = 0m;

            foreach (var item in itens)
            {
                decimal qtd = item.Quantidade <= 0m ? 1m : item.Quantidade;
                item.Quantidade = Math.Round(qtd, 3, MidpointRounding.AwayFromZero);
                item.ValorVenda = Math.Round(Math.Max(0m, item.ValorVenda), 2, MidpointRounding.AwayFromZero);
                item.Descontos = Math.Round(Math.Max(0m, item.Descontos), 2, MidpointRounding.AwayFromZero);
                item.Acrescimos = Math.Round(Math.Max(0m, item.Acrescimos), 2, MidpointRounding.AwayFromZero);
                item.ValorLiquido = CalcularLiquidoItem(item.ValorVenda, item.Quantidade, item.Descontos, item.Acrescimos);

                totalVenda += Math.Round(item.ValorVenda * item.Quantidade, 2, MidpointRounding.AwayFromZero);
                totalDescontos += item.Descontos;
                totalAcrescimos += item.Acrescimos;
                totalLiquido += item.ValorLiquido;
            }

            pedido.TotalVenda = Math.Round(totalVenda, 2, MidpointRounding.AwayFromZero);
            pedido.TotalDescontos = Math.Round(totalDescontos, 2, MidpointRounding.AwayFromZero);
            pedido.TotalAcrescimos = Math.Round(totalAcrescimos, 2, MidpointRounding.AwayFromZero);
            pedido.ValorLiquido = Math.Round(totalLiquido, 2, MidpointRounding.AwayFromZero);
        }

        // =====================================================================
        // CONSULTAS
        // =====================================================================

        public static ResumoPedidosVenda ListarPedidos(
            DateTime? dataInicio = null,
            DateTime? dataFim = null,
            string? entidadeUuid = null,
            string? intermediarioUuid = null,
            string? busca = null)
        {
            GarantirTabelasPedidosVenda();
            using var db = new AppDbContext();

            var query = db.PedidosVenda
                .AsNoTracking()
                .Include(p => p.Entidade)
                .Include(p => p.Intermediario)
                .Include(p => p.ContaPR)
                .AsQueryable();

            if (dataInicio.HasValue)
            {
                DateTime ini = dataInicio.Value.Date;
                query = query.Where(p => p.DataEmissao >= ini);
            }

            if (dataFim.HasValue)
            {
                DateTime fim = dataFim.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(p => p.DataEmissao <= fim);
            }

            if (!string.IsNullOrWhiteSpace(entidadeUuid))
                query = query.Where(p => p.EntidadeUuid == entidadeUuid);

            if (!string.IsNullOrWhiteSpace(intermediarioUuid))
                query = query.Where(p => p.IntermediarioUuid == intermediarioUuid);

            var lista = query
                .OrderByDescending(p => p.DataEmissao)
                .ThenByDescending(p => p.CriadoEm)
                .ToList();

            if (!string.IsNullOrWhiteSpace(busca))
            {
                string termo = busca.Trim();
                lista = lista.Where(p =>
                    (!string.IsNullOrWhiteSpace(p.NrPedidoExterno) && p.NrPedidoExterno.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.Descricao) && p.Descricao.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.NomeEntidade) && p.NomeEntidade.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.NomeIntermediario) && p.NomeIntermediario.Contains(termo, StringComparison.OrdinalIgnoreCase))
                ).ToList();
            }

            return new ResumoPedidosVenda
            {
                Registros = lista,
                TotalBruto = lista.Sum(p => p.TotalVenda),
                TotalDescontos = lista.Sum(p => p.TotalDescontos),
                TotalAcrescimos = lista.Sum(p => p.TotalAcrescimos),
                TotalLiquido = lista.Sum(p => p.ValorLiquido)
            };
        }

        public static PedidoVenda? ObterPorUuid(string pedidoVendaUuid)
        {
            GarantirTabelasPedidosVenda();
            using var db = new AppDbContext();

            return db.PedidosVenda
                .AsNoTracking()
                .Include(p => p.Entidade)
                .Include(p => p.Intermediario)
                .Include(p => p.Categoria)
                .Include(p => p.ContaCorrente)
                .Include(p => p.ContaPR)
                .Include(p => p.Itens)
                    .ThenInclude(i => i.Produto)
                .FirstOrDefault(p => p.PedidoVendaUuid == pedidoVendaUuid);
        }

        // =====================================================================
        // GRAVAÇÃO + ENVIO AUTOMÁTICO PARA CONTAS A RECEBER
        // =====================================================================

        public static PedidoVenda SalvarPedidoVenda(
            PedidoVenda dadosCabecalho,
            List<PedidoVendaItem> itens,
            bool ehEdicao)
        {
            GarantirTabelasPedidosVenda();

            string descricao = (dadosCabecalho.Descricao ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(descricao))
                throw new InvalidOperationException("Informe a descrição do Pedido de Venda.");

            if (descricao.Length > 150)
                descricao = descricao.Substring(0, 150);

            string? nrPedidoExterno = string.IsNullOrWhiteSpace(dadosCabecalho.NrPedidoExterno)
                ? null
                : dadosCabecalho.NrPedidoExterno.Trim();
            if (nrPedidoExterno != null && nrPedidoExterno.Length > 50)
                nrPedidoExterno = nrPedidoExterno.Substring(0, 50);

            if (itens == null || itens.Count == 0)
                throw new InvalidOperationException("Adicione pelo menos um produto no detalhe do Pedido de Venda.");

            if (dadosCabecalho.PrazoPagamentoDias < 0)
                throw new InvalidOperationException("O prazo de pagamento (em dias) não pode ser negativo.");

            RecalcularTotaisPedido(dadosCabecalho, itens);

            if (dadosCabecalho.ValorLiquido <= 0m)
                throw new InvalidOperationException("O valor líquido do pedido deve ser maior que zero.");

            using var db = new AppDbContext();
            using var transaction = db.Database.BeginTransaction();

            try
            {
                string userEfetivo = !string.IsNullOrWhiteSpace(dadosCabecalho.UsuarioUuid)
                    ? dadosCabecalho.UsuarioUuid
                    : ObterUsuarioUuidLocal(db);

                string categoriaReceitaUuid = ResolverCategoriaReceita(db, dadosCabecalho.CategoriaUuid, userEfetivo);
                DateTime dataEmissao = dadosCabecalho.DataEmissao == default ? DateTime.Today : dadosCabecalho.DataEmissao.Date;
                DateTime dataVencimento = dataEmissao.AddDays(dadosCabecalho.PrazoPagamentoDias);
                string? entidadeFinanceiroUuid = !string.IsNullOrWhiteSpace(dadosCabecalho.EntidadeUuid)
                    ? dadosCabecalho.EntidadeUuid
                    : dadosCabecalho.IntermediarioUuid;

                PedidoVenda entidadePedido;

                if (ehEdicao)
                {
                    entidadePedido = db.PedidosVenda
                        .Include(p => p.Itens)
                        .FirstOrDefault(p => p.PedidoVendaUuid == dadosCabecalho.PedidoVendaUuid)
                        ?? throw new InvalidOperationException("Pedido de Venda não encontrado para edição.");

                    if (!string.IsNullOrWhiteSpace(entidadePedido.ContasPRUuid))
                    {
                        var tituloExistente = db.ContasPR.FirstOrDefault(c => c.ContasPRUuid == entidadePedido.ContasPRUuid);
                        if (tituloExistente != null && tituloExistente.EstaQuitado)
                        {
                            throw new InvalidOperationException(
                                "O título deste pedido no Contas a Receber já foi baixado/recebido. " +
                                "Estorne a baixa no Contas a Receber antes de alterar o pedido.");
                        }
                    }

                    entidadePedido.NrPedidoExterno = nrPedidoExterno;
                    entidadePedido.DataEmissao = dataEmissao;
                    entidadePedido.EntidadeUuid = string.IsNullOrWhiteSpace(dadosCabecalho.EntidadeUuid) ? null : dadosCabecalho.EntidadeUuid;
                    entidadePedido.IntermediarioUuid = string.IsNullOrWhiteSpace(dadosCabecalho.IntermediarioUuid) ? null : dadosCabecalho.IntermediarioUuid;
                    entidadePedido.Descricao = descricao;
                    entidadePedido.TotalVenda = dadosCabecalho.TotalVenda;
                    entidadePedido.TotalDescontos = dadosCabecalho.TotalDescontos;
                    entidadePedido.TotalAcrescimos = dadosCabecalho.TotalAcrescimos;
                    entidadePedido.ValorLiquido = dadosCabecalho.ValorLiquido;
                    entidadePedido.PrazoPagamentoDias = dadosCabecalho.PrazoPagamentoDias;
                    entidadePedido.CategoriaUuid = categoriaReceitaUuid;
                    entidadePedido.ContaUuid = string.IsNullOrWhiteSpace(dadosCabecalho.ContaUuid) ? null : dadosCabecalho.ContaUuid;
                    entidadePedido.UpdatedAt = DateTime.UtcNow;

                    if (entidadePedido.Itens.Count > 0)
                    {
                        db.PedidosVendaItens.RemoveRange(entidadePedido.Itens);
                    }
                }
                else
                {
                    entidadePedido = new PedidoVenda
                    {
                        PedidoVendaUuid = string.IsNullOrWhiteSpace(dadosCabecalho.PedidoVendaUuid)
                            ? Guid.NewGuid().ToString()
                            : dadosCabecalho.PedidoVendaUuid,
                        UsuarioUuid = userEfetivo,
                        NrPedidoExterno = nrPedidoExterno,
                        DataEmissao = dataEmissao,
                        EntidadeUuid = string.IsNullOrWhiteSpace(dadosCabecalho.EntidadeUuid) ? null : dadosCabecalho.EntidadeUuid,
                        IntermediarioUuid = string.IsNullOrWhiteSpace(dadosCabecalho.IntermediarioUuid) ? null : dadosCabecalho.IntermediarioUuid,
                        Descricao = descricao,
                        TotalVenda = dadosCabecalho.TotalVenda,
                        TotalDescontos = dadosCabecalho.TotalDescontos,
                        TotalAcrescimos = dadosCabecalho.TotalAcrescimos,
                        ValorLiquido = dadosCabecalho.ValorLiquido,
                        PrazoPagamentoDias = dadosCabecalho.PrazoPagamentoDias,
                        CategoriaUuid = categoriaReceitaUuid,
                        ContaUuid = string.IsNullOrWhiteSpace(dadosCabecalho.ContaUuid) ? null : dadosCabecalho.ContaUuid,
                        CriadoEm = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };

                    db.PedidosVenda.Add(entidadePedido);
                }

                string descTitulo = $"PV: {descricao}";
                if (descTitulo.Length > 150)
                    descTitulo = descTitulo.Substring(0, 150);

                string numeroDoc = !string.IsNullOrWhiteSpace(nrPedidoExterno)
                    ? (nrPedidoExterno.Length > 35 ? nrPedidoExterno.Substring(0, 35) : nrPedidoExterno)
                    : $"PV-{entidadePedido.PedidoVendaUuid.Substring(0, 8).ToUpperInvariant()}";

                ContaPR? contaReceber = !string.IsNullOrWhiteSpace(entidadePedido.ContasPRUuid)
                    ? db.ContasPR.FirstOrDefault(c => c.ContasPRUuid == entidadePedido.ContasPRUuid)
                    : null;

                if (contaReceber == null)
                {
                    contaReceber = new ContaPR
                    {
                        ContasPRUuid = Guid.NewGuid().ToString(),
                        LoteUuid = Guid.NewGuid().ToString(),
                        Tipo = "R",
                        UsuarioUuid = userEfetivo,
                        ContaUuid = entidadePedido.ContaUuid,
                        CategoriaUuid = categoriaReceitaUuid,
                        EntidadeUuid = entidadeFinanceiroUuid,
                        Descricao = descTitulo,
                        NumeroDocumento = numeroDoc,
                        DataLancamento = dataEmissao,
                        DataVencimento = dataVencimento,
                        ValorBase = entidadePedido.ValorLiquido,
                        ModoParcelamento = "R",
                        NumeroParcela = 1,
                        TotalParcelas = 1,
                        IntervaloDias = Math.Max(1, entidadePedido.PrazoPagamentoDias),
                        Valor = entidadePedido.ValorLiquido,
                        CriadoEm = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };

                    db.ContasPR.Add(contaReceber);
                    entidadePedido.ContasPRUuid = contaReceber.ContasPRUuid;
                }
                else
                {
                    contaReceber.ContaUuid = entidadePedido.ContaUuid;
                    contaReceber.CategoriaUuid = categoriaReceitaUuid;
                    contaReceber.EntidadeUuid = entidadeFinanceiroUuid;
                    contaReceber.Descricao = descTitulo;
                    contaReceber.NumeroDocumento = numeroDoc;
                    contaReceber.DataLancamento = dataEmissao;
                    contaReceber.DataVencimento = dataVencimento;
                    contaReceber.ValorBase = entidadePedido.ValorLiquido;
                    contaReceber.Valor = entidadePedido.ValorLiquido;
                    contaReceber.IntervaloDias = Math.Max(1, entidadePedido.PrazoPagamentoDias);
                    contaReceber.UpdatedAt = DateTime.UtcNow;
                }

                foreach (var item in itens)
                {
                    var novoItem = new PedidoVendaItem
                    {
                        PedidoVendaItemUuid = Guid.NewGuid().ToString(),
                        PedidoVendaUuid = entidadePedido.PedidoVendaUuid,
                        UsuarioUuid = userEfetivo,
                        ProdutoUuid = item.ProdutoUuid,
                        Quantidade = item.Quantidade,
                        ValorVenda = item.ValorVenda,
                        Descontos = item.Descontos,
                        Acrescimos = item.Acrescimos,
                        ValorLiquido = item.ValorLiquido,
                        DataCadastro = item.DataCadastro == default ? DateTime.Today : item.DataCadastro.Date
                    };

                    db.PedidosVendaItens.Add(novoItem);
                }

                db.SaveChanges();
                transaction.Commit();
                return entidadePedido;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // =====================================================================
        // EXCLUSÃO
        // =====================================================================

        public static void ExcluirPedidoVenda(string pedidoVendaUuid)
        {
            GarantirTabelasPedidosVenda();
            using var db = new AppDbContext();
            using var transaction = db.Database.BeginTransaction();

            try
            {
                var pedido = db.PedidosVenda
                    .Include(p => p.Itens)
                    .FirstOrDefault(p => p.PedidoVendaUuid == pedidoVendaUuid);

                if (pedido == null)
                    return;

                if (!string.IsNullOrWhiteSpace(pedido.ContasPRUuid))
                {
                    var contaReceber = db.ContasPR.FirstOrDefault(c => c.ContasPRUuid == pedido.ContasPRUuid);
                    if (contaReceber != null)
                    {
                        if (contaReceber.EstaQuitado)
                        {
                            throw new InvalidOperationException(
                                "Não é possível excluir este Pedido de Venda porque o título no Contas a Receber já foi baixado. " +
                                "Estorne primeiro a baixa no Contas a Receber.");
                        }

                        db.ContasPR.Remove(contaReceber);
                    }
                }

                if (pedido.Itens.Count > 0)
                    db.PedidosVendaItens.RemoveRange(pedido.Itens);

                db.PedidosVenda.Remove(pedido);
                db.SaveChanges();
                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // =====================================================================
        // APOIO
        // =====================================================================

        private static string ResolverCategoriaReceita(AppDbContext db, string? categoriaInformada, string usuarioUuid)
        {
            if (!string.IsNullOrWhiteSpace(categoriaInformada))
            {
                bool existe = db.Categorias.AsNoTracking().Any(c => c.CategoriaUuid == categoriaInformada);
                if (existe)
                    return categoriaInformada;
            }

            var catExistente = db.Categorias
                .AsNoTracking()
                .Where(c => c.Tipo == "C" && c.AceitaLancamento)
                .OrderBy(c => c.Descricao)
                .FirstOrDefault();

            if (catExistente != null)
                return catExistente.CategoriaUuid;

            var novaCat = new Categoria
            {
                CategoriaUuid = Guid.NewGuid().ToString(),
                UsuarioUuid = usuarioUuid,
                Descricao = "Vendas de Produtos",
                Tipo = "C",
                Nivel = 1,
                AceitaLancamento = true,
                CriadoEm = DateTime.UtcNow,
                AtualizadoEm = DateTime.UtcNow
            };

            db.Categorias.Add(novaCat);
            db.SaveChanges();
            return novaCat.CategoriaUuid;
        }

        private static string ObterUsuarioUuidLocal(AppDbContext db)
        {
            string? u = App.SupabaseClient?.Auth.CurrentUser?.Id;
            if (!string.IsNullOrWhiteSpace(u))
                return u;

            u = db.ContasPR
                .AsNoTracking()
                .Where(c => c.UsuarioUuid != null && c.UsuarioUuid != "")
                .Select(c => c.UsuarioUuid)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(u))
                return u;

            u = db.LancamentosConta
                .AsNoTracking()
                .Where(l => l.UsuarioUuid != null && l.UsuarioUuid != "")
                .Select(l => l.UsuarioUuid)
                .FirstOrDefault();

            return u ?? string.Empty;
        }
    }
}