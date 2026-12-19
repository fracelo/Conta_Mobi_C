using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ContaMobi.Models;
using System;
using System.IO;
using System.Linq;

namespace ContaMobi.Data
{
    public class AppDbContext : DbContext
    {
        private static readonly object _syncMigracao = new();
        private static string? _ultimoBancoVerificado = null;
        private static string? _usuarioAtualUuid = null;

        private readonly string? _caminhoCustomizado;

        public DbSet<Plano> Planos { get; set; }
        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<Banco> Bancos { get; set; }
        public DbSet<Categoria> Categorias { get; set; }
        public DbSet<ContaCorrente> ContasCorrentes { get; set; }
        public DbSet<SaldoContaCorrente> SaldoContasCorrentes { get; set; }
        public DbSet<SaldoContaCorrente> SaldosContasCorrentes => Set<SaldoContaCorrente>();
        public DbSet<Orcamento> Orcamentos { get; set; }
        public DbSet<Entidade> Entidades { get; set; }
        public DbSet<Contato> Contatos { get; set; }
        public DbSet<LancamentoConta> LancamentosConta { get; set; }
        public DbSet<ContaPR> ContasPR { get; set; }
        public DbSet<ContaPRParcela> ContasPRParcelas { get; set; }
        public DbSet<Bandeira> Bandeiras { get; set; }
        public DbSet<CartaoCredito> CartoesCredito { get; set; }
        public DbSet<FaturaCartao> FaturasCartao { get; set; }
        public DbSet<LancamentoCartao> LancamentosCartao { get; set; }
        public DbSet<CategoriaProduto> CategoriasProdutos { get; set; }
        public DbSet<Produto> Produtos { get; set; }
        public DbSet<PedidoVenda> PedidosVenda { get; set; }
        public DbSet<PedidoVendaItem> PedidosVendaItens { get; set; }

        public AppDbContext()
        {
            GarantirColunasUmaVez();
        }

        internal AppDbContext(string caminhoCustomizado)
        {
            _caminhoCustomizado = caminhoCustomizado;
        }

        /// <summary>
        /// Define o usuário autenticado atual para isolar o banco SQLite em contamobi_{usuarioUuid}.db.
        /// Deve ser chamado logo após o login no Supabase (e com null ao encerrar sessão/trocar usuário).
        /// </summary>
        public static void DefinirUsuarioAtual(string? usuarioUuid)
        {
            lock (_syncMigracao)
            {
                string? novoId = string.IsNullOrWhiteSpace(usuarioUuid) ? null : usuarioUuid.Trim();
                if (!string.Equals(_usuarioAtualUuid, novoId, StringComparison.OrdinalIgnoreCase))
                {
                    _usuarioAtualUuid = novoId;
                    _ultimoBancoVerificado = null;
                    SqliteConnection.ClearAllPools();
                }
            }
        }

        public static string ObterPastaDados()
        {
            string pastaApp = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ContaMobi");

            if (!Directory.Exists(pastaApp))
            {
                Directory.CreateDirectory(pastaApp);
            }

            return pastaApp;
        }

        public static string ObterCaminhoBancoLegado()
        {
            return Path.Combine(ObterPastaDados(), "contamobi.db");
        }

        public static string ObterCaminhoBancoUsuario(string usuarioUuid)
        {
            string idLimpo = SanitizarNomeArquivo(usuarioUuid);
            return Path.Combine(ObterPastaDados(), $"contamobi_{idLimpo}.db");
        }

        public static string ObterCaminhoBancoSqlite()
        {
            string? uid = _usuarioAtualUuid;

            if (string.IsNullOrWhiteSpace(uid))
            {
                uid = App.SupabaseClient?.Auth.CurrentUser?.Id;
            }

            if (!string.IsNullOrWhiteSpace(uid))
            {
                return ObterCaminhoBancoUsuario(uid);
            }

            return ObterCaminhoBancoLegado();
        }

        /// <summary>
        /// Se existir o banco antigo (contamobi.db) e o banco individual deste usuário ainda não existir,
        /// copia o banco legado SOMENTE se houver registros financeiros pertencentes a este usuário.
        /// </summary>
        public static bool MigrarBancoLegadoSePertencerAoUsuario(string usuarioUuid)
        {
            if (string.IsNullOrWhiteSpace(usuarioUuid))
                return false;

            string caminhoLegado = ObterCaminhoBancoLegado();
            string caminhoNovo = ObterCaminhoBancoUsuario(usuarioUuid);

            if (!File.Exists(caminhoLegado) || File.Exists(caminhoNovo))
                return false;

            try
            {
                SqliteConnection.ClearAllPools();

                using var dbLegado = new AppDbContext(caminhoLegado);
                string uid = usuarioUuid.Trim();

                bool pertenceAoUsuario =
                    dbLegado.ContasCorrentes.AsNoTracking().Any(c => c.UsuarioUuid == uid) ||
                    dbLegado.LancamentosConta.AsNoTracking().Any(l => l.UsuarioUuid == uid) ||
                    dbLegado.ContasPR.AsNoTracking().Any(p => p.UsuarioUuid == uid) ||
                    dbLegado.CartoesCredito.AsNoTracking().Any(c => c.UsuarioUuid == uid) ||
                    dbLegado.Categorias.AsNoTracking().Any(c => c.UsuarioUuid == uid);

                SqliteConnection.ClearAllPools();

                if (!pertenceAoUsuario)
                    return false;

                File.Copy(caminhoLegado, caminhoNovo, overwrite: false);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO MIGRACAO BANCO LEGADO]: {ex.Message}");
                return false;
            }
        }

        private static string SanitizarNomeArquivo(string valor)
        {
            var invalidos = Path.GetInvalidFileNameChars();
            return new string(valor.Trim().Where(c => !invalidos.Contains(c)).ToArray());
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            string caminhoBanco = !string.IsNullOrWhiteSpace(_caminhoCustomizado)
                ? _caminhoCustomizado
                : ObterCaminhoBancoSqlite();

            optionsBuilder.UseSqlite($"Data Source={caminhoBanco}");
        }

        private static void GarantirColunasUmaVez()
        {
            string caminhoBanco = ObterCaminhoBancoSqlite();

            if (string.Equals(_ultimoBancoVerificado, caminhoBanco, StringComparison.OrdinalIgnoreCase))
                return;

            lock (_syncMigracao)
            {
                if (string.Equals(_ultimoBancoVerificado, caminhoBanco, StringComparison.OrdinalIgnoreCase))
                    return;

                if (!File.Exists(caminhoBanco))
                    return;

                AplicarColunasNoSqlite(caminhoBanco);
                _ultimoBancoVerificado = caminhoBanco;
            }
        }

        public void GarantirColunasAtualizadas()
        {
            lock (_syncMigracao)
            {
                string caminhoBanco = !string.IsNullOrWhiteSpace(_caminhoCustomizado)
                    ? _caminhoCustomizado
                    : ObterCaminhoBancoSqlite();

                if (!File.Exists(caminhoBanco))
                    return;

                AplicarColunasNoSqlite(caminhoBanco);
                if (string.IsNullOrWhiteSpace(_caminhoCustomizado))
                {
                    _ultimoBancoVerificado = caminhoBanco;
                }
            }
        }

        private static void AplicarColunasNoSqlite(string caminhoBanco)
        {
            try
            {
                using var conn = new SqliteConnection($"Data Source={caminhoBanco}");
                conn.Open();

                GarantirColunaSqlite(conn, "lancamentos_contas", "transferencia_uuid", "TEXT NULL");

                GarantirColunaSqlite(conn, "contas_pr", "loteuuid", "TEXT NOT NULL DEFAULT ''");
                GarantirColunaSqlite(conn, "contas_pr", "valor_base", "NUMERIC(15, 2) NOT NULL DEFAULT 0.00");
                GarantirColunaSqlite(conn, "contas_pr", "modo_parcelamento", "TEXT NOT NULL DEFAULT 'R'");
                GarantirColunaSqlite(conn, "contas_pr", "numero_parcela", "INTEGER NOT NULL DEFAULT 1");
                GarantirColunaSqlite(conn, "contas_pr", "total_parcelas", "INTEGER NOT NULL DEFAULT 1");
                GarantirColunaSqlite(conn, "contas_pr", "intervalo_dias", "INTEGER NOT NULL DEFAULT 30");
                GarantirColunaSqlite(conn, "contas_pr", "lancamento_baixa_uuid", "TEXT NULL");

                GarantirColunaSqlite(conn, "cartoes_credito", "taxa_juros_rotativo", "NUMERIC(15, 4) NOT NULL DEFAULT 0.0000");
                GarantirColunaSqlite(conn, "cartoes_credito", "tipo_taxa_juros", "TEXT NOT NULL DEFAULT 'M'");

                GarantirTabelasProdutosSqlite(conn);
                GarantirTabelasPedidosVendaSqlite(conn);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GARANTIR COLUNAS SQLITE]: {ex.Message}");
            }
        }

        private static void GarantirTabelasProdutosSqlite(SqliteConnection conn)
        {
            try
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        CREATE TABLE IF NOT EXISTS categorias_produtos (
                            categoriaprouuid TEXT PRIMARY KEY NOT NULL,
                            usuariouuid TEXT NOT NULL,
                            descricao TEXT NOT NULL
                        );";
                    cmd.ExecuteNonQuery();
                }

                GarantirColunaSqlite(conn, "categorias_produtos", "usuariouuid", "TEXT NOT NULL DEFAULT ''");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        CREATE INDEX IF NOT EXISTS idx_categorias_produtos_usuario
                        ON categorias_produtos (usuariouuid);

                        CREATE TABLE IF NOT EXISTS produtos (
                            produtouuid TEXT PRIMARY KEY NOT NULL,
                            usuariouuid TEXT NOT NULL,
                            categoriaprouuid TEXT NULL,
                            codigo_barras TEXT NULL,
                            codigo_interno TEXT NULL,
                            codigo_externo TEXT NULL,
                            descricao TEXT NOT NULL,
                            valor_compra NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            valor_venda NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            valor_liquido NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            data_update TEXT NOT NULL,
                            FOREIGN KEY (categoriaprouuid) REFERENCES categorias_produtos(categoriaprouuid)
                        );";
                    cmd.ExecuteNonQuery();
                }

                GarantirColunaSqlite(conn, "produtos", "valor_venda", "NUMERIC(12, 2) NOT NULL DEFAULT 0.00");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        CREATE UNIQUE INDEX IF NOT EXISTS uq_produtos_codigo_interno
                        ON produtos (codigo_interno)
                        WHERE codigo_interno IS NOT NULL AND TRIM(codigo_interno) <> '';

                        CREATE UNIQUE INDEX IF NOT EXISTS uq_produtos_codigo_externo
                        ON produtos (codigo_externo)
                        WHERE codigo_externo IS NOT NULL AND TRIM(codigo_externo) <> '';

                        CREATE INDEX IF NOT EXISTS idx_produtos_codigo_barras
                        ON produtos (codigo_barras);";
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GARANTIR TABELAS PRODUTOS]: {ex.Message}");
            }
        }

        private static void GarantirTabelasPedidosVendaSqlite(SqliteConnection conn)
        {
            try
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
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
                            updated_at TEXT NULL,
                            FOREIGN KEY (entidadeuuid) REFERENCES entidades(entidadeuuid),
                            FOREIGN KEY (intermediariouuid) REFERENCES entidades(entidadeuuid),
                            FOREIGN KEY (categoriauuid) REFERENCES Categorias(categoriauuid),
                            FOREIGN KEY (contauuid) REFERENCES ContasCorrentes(contauuid),
                            FOREIGN KEY (contaspruuid) REFERENCES contas_pr(contaspruuid)
                        );";
                    cmd.ExecuteNonQuery();
                }

                GarantirColunaSqlite(conn, "pedidos_venda", "nr_pedido_externo", "TEXT NULL");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_usuario ON pedidos_venda (usuariouuid);
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_nr_externo ON pedidos_venda (nr_pedido_externo);
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_data ON pedidos_venda (data_emissao);
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_entidade ON pedidos_venda (entidadeuuid);
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_intermediario ON pedidos_venda (intermediariouuid);
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_contaspr ON pedidos_venda (contaspruuid);

                        CREATE TABLE IF NOT EXISTS pedidos_venda_itens (
                            pedidovendaitemuuid TEXT PRIMARY KEY NOT NULL,
                            pedidovendauuid TEXT NOT NULL,
                            usuariouuid TEXT NOT NULL,
                            produtouuid TEXT NOT NULL,
                            quantidade NUMERIC(12, 3) NOT NULL DEFAULT 1.000,
                            valor_venda NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            descontos NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            acrescimos NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            valor_liquido NUMERIC(12, 2) NOT NULL DEFAULT 0.00,
                            data_cadastro TEXT NOT NULL,
                            FOREIGN KEY (pedidovendauuid) REFERENCES pedidos_venda(pedidovendauuid) ON DELETE CASCADE,
                            FOREIGN KEY (produtouuid) REFERENCES produtos(produtouuid)
                        );

                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_itens_pedido ON pedidos_venda_itens (pedidovendauuid);
                        CREATE INDEX IF NOT EXISTS idx_pedidos_venda_itens_produto ON pedidos_venda_itens (produtouuid);";
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO GARANTIR TABELAS PEDIDOS VENDA]: {ex.Message}");
            }
        }

        private static void GarantirColunaSqlite(SqliteConnection conn, string tabela, string coluna, string definicaoSql)
        {
            try
            {
                using (var cmdTabela = conn.CreateCommand())
                {
                    cmdTabela.CommandText = "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND lower(name) = lower(@tabela);";
                    cmdTabela.Parameters.AddWithValue("@tabela", tabela);
                    long existeTabela = Convert.ToInt64(cmdTabela.ExecuteScalar() ?? 0L);
                    if (existeTabela == 0)
                        return;
                }

                bool colunaExiste = false;
                using (var cmdCheck = conn.CreateCommand())
                {
                    cmdCheck.CommandText = $"PRAGMA table_info(\"{tabela}\");";
                    using var reader = cmdCheck.ExecuteReader();
                    while (reader.Read())
                    {
                        string nomeColuna = reader["name"]?.ToString() ?? string.Empty;
                        if (string.Equals(nomeColuna, coluna, StringComparison.OrdinalIgnoreCase))
                        {
                            colunaExiste = true;
                            break;
                        }
                    }
                }

                if (!colunaExiste)
                {
                    using var cmdAlter = conn.CreateCommand();
                    cmdAlter.CommandText = $"ALTER TABLE \"{tabela}\" ADD COLUMN \"{coluna}\" {definicaoSql};";
                    cmdAlter.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ERRO ALTER TABLE {tabela}.{coluna}]: {ex.Message}");
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Plano>(entity =>
            {
                entity.HasKey(e => e.PlanoUuid);
                entity.Property(e => e.Valor).HasColumnType("decimal(15,2)");
                entity.Property(e => e.ValorAnualParcela).HasColumnType("decimal(15,2)");
                entity.Property(e => e.ValorAnualTotal).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => e.Codigo).IsUnique();
            });

            modelBuilder.Entity<Usuario>(entity =>
            {
                entity.HasKey(e => e.UsuarioUuid);
                entity.HasOne(e => e.Plano)
                      .WithMany()
                      .HasForeignKey(e => e.PlanoUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<Banco>(entity =>
            {
                entity.HasKey(e => e.CodigoBanco);
            });

            modelBuilder.Entity<Categoria>(entity =>
            {
                entity.HasKey(e => e.CategoriaUuid);
                entity.HasOne(e => e.CategoriaPai)
                      .WithMany(e => e.Subcategorias)
                      .HasForeignKey(e => e.PaiUuid)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ContaCorrente>(entity =>
            {
                entity.HasKey(e => e.ContaUuid);
                entity.Property(e => e.SaldoInicial).HasColumnType("decimal(15,2)");
                entity.HasOne(e => e.Banco)
                      .WithMany()
                      .HasForeignKey(e => e.CodigoBanco)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<SaldoContaCorrente>(entity =>
            {
                entity.HasKey(e => e.SaldoId);
                entity.Property(e => e.SaldoInicial).HasColumnType("decimal(15,2)");
                entity.Property(e => e.TotalCredito).HasColumnType("decimal(15,2)");
                entity.Property(e => e.TotalDebito).HasColumnType("decimal(15,2)");
                entity.Property(e => e.SaldoFinal).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => new { e.ContaUuid, e.Data }).IsUnique();
                entity.HasOne(e => e.ContaCorrente)
                      .WithMany()
                      .HasForeignKey(e => e.ContaUuid)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Orcamento>(entity =>
            {
                entity.HasKey(e => e.OrcamentoUuid);
                entity.Property(e => e.ValorPlanejado).HasColumnType("decimal(15,2)");
                entity.Property(e => e.ValorRealizado).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => new { e.UsuarioUuid, e.CategoriaUuid, e.Ano, e.Mes }).IsUnique();
                entity.HasOne(e => e.Categoria)
                      .WithMany()
                      .HasForeignKey(e => e.CategoriaUuid)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Entidade>(entity =>
            {
                entity.HasKey(e => e.EntidadeUuid);
            });

            modelBuilder.Entity<Contato>(entity =>
            {
                entity.HasKey(e => e.ContatoUuid);
                entity.HasOne(e => e.Entidade)
                      .WithMany(e => e.Contatos)
                      .HasForeignKey(e => e.EntidadeUuid)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LancamentoConta>(entity =>
            {
                entity.HasKey(e => e.LancamentoUuid);
                entity.Property(e => e.Valor).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => new { e.ContaUuid, e.DataLancamento });
                entity.HasOne(e => e.ContaCorrente)
                      .WithMany()
                      .HasForeignKey(e => e.ContaUuid)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Categoria)
                      .WithMany()
                      .HasForeignKey(e => e.CategoriaUuid)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Entidade)
                      .WithMany()
                      .HasForeignKey(e => e.EntidadeUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<ContaPR>(entity =>
            {
                entity.HasKey(e => e.ContasPRUuid);
                entity.Property(e => e.ValorBase).HasColumnType("decimal(15,2)");
                entity.Property(e => e.Valor).HasColumnType("decimal(15,2)");
                entity.Property(e => e.Multa).HasColumnType("decimal(15,2)");
                entity.Property(e => e.Juro).HasColumnType("decimal(15,2)");
                entity.Property(e => e.Acrescimo).HasColumnType("decimal(15,2)");
                entity.Property(e => e.Desconto).HasColumnType("decimal(15,2)");
                entity.Property(e => e.ValorPago).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => new { e.Tipo, e.DataVencimento });
                entity.HasIndex(e => e.LoteUuid);
                entity.HasOne(e => e.ContaCorrente)
                      .WithMany()
                      .HasForeignKey(e => e.ContaUuid)
                      .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(e => e.Categoria)
                      .WithMany()
                      .HasForeignKey(e => e.CategoriaUuid)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Entidade)
                      .WithMany()
                      .HasForeignKey(e => e.EntidadeUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<ContaPRParcela>(entity =>
            {
                entity.HasKey(e => e.ParcelaUuid);
                entity.Property(e => e.ValorBase).HasColumnType("decimal(15,2)");
                entity.Property(e => e.ValorParcela).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => e.LoteUuid);
                entity.HasIndex(e => e.ContasPRUuid);
            });

            modelBuilder.Entity<Bandeira>(entity =>
            {
                entity.HasKey(e => e.BandeiraUuid);
            });

            modelBuilder.Entity<CartaoCredito>(entity =>
            {
                entity.HasKey(e => e.CartaoUuid);
                entity.Property(e => e.LimiteTotal).HasColumnType("decimal(15,2)");
                entity.Property(e => e.LimiteAtual).HasColumnType("decimal(15,2)");
                entity.Property(e => e.TaxaJurosRotativo).HasColumnType("decimal(15,4)");
                entity.HasOne(e => e.Bandeira)
                      .WithMany()
                      .HasForeignKey(e => e.BandeiraUuid)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.ContaCorrente)
                      .WithMany()
                      .HasForeignKey(e => e.ContaUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<FaturaCartao>(entity =>
            {
                entity.HasKey(e => e.FaturaUuid);
                entity.Property(e => e.TotalFatura).HasColumnType("decimal(15,2)");
                entity.Property(e => e.TotalPago).HasColumnType("decimal(15,2)");
                entity.Property(e => e.SaldoFatura).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => new { e.CartaoUuid, e.MesAnoFatura }).IsUnique();
                entity.HasOne(e => e.CartaoCredito)
                      .WithMany(c => c.Faturas)
                      .HasForeignKey(e => e.CartaoUuid)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LancamentoCartao>(entity =>
            {
                entity.HasKey(e => e.LancamentoCartaoUuid);
                entity.Property(e => e.ValorParcela).HasColumnType("decimal(15,2)");
                entity.HasIndex(e => e.FaturaUuid);
                entity.HasIndex(e => e.GrupoParcelamentoUuid);
                entity.HasOne(e => e.CartaoCredito)
                      .WithMany()
                      .HasForeignKey(e => e.CartaoUuid)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.FaturaCartao)
                      .WithMany(f => f.Lancamentos)
                      .HasForeignKey(e => e.FaturaUuid)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Categoria)
                      .WithMany()
                      .HasForeignKey(e => e.CategoriaUuid)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Entidade)
                      .WithMany()
                      .HasForeignKey(e => e.EntidadeUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<CategoriaProduto>(entity =>
            {
                entity.ToTable("categorias_produtos");
                entity.HasKey(e => e.CategoriaProUuid);
                entity.HasIndex(e => e.UsuarioUuid).HasDatabaseName("idx_categorias_produtos_usuario");
            });

            modelBuilder.Entity<Produto>(entity =>
            {
                entity.ToTable("produtos");
                entity.HasKey(e => e.ProdutoUuid);
                entity.Property(e => e.ValorCompra).HasColumnType("decimal(12,2)");
                entity.Property(e => e.ValorVenda).HasColumnType("decimal(12,2)");
                entity.Property(e => e.ValorLiquido).HasColumnType("decimal(12,2)");
                entity.HasIndex(e => e.UsuarioUuid);
                entity.HasIndex(e => e.CategoriaProUuid);
                entity.HasIndex(e => e.CodigoBarras).HasDatabaseName("idx_produtos_codigo_barras");
                entity.HasIndex(e => e.CodigoInterno)
                      .IsUnique()
                      .HasDatabaseName("uq_produtos_codigo_interno")
                      .HasFilter("codigo_interno IS NOT NULL AND TRIM(codigo_interno) <> ''");
                entity.HasIndex(e => e.CodigoExterno)
                      .IsUnique()
                      .HasDatabaseName("uq_produtos_codigo_externo")
                      .HasFilter("codigo_externo IS NOT NULL AND TRIM(codigo_externo) <> ''");
                entity.HasOne(e => e.CategoriaProduto)
                      .WithMany()
                      .HasForeignKey(e => e.CategoriaProUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<PedidoVenda>(entity =>
            {
                entity.ToTable("pedidos_venda");
                entity.HasKey(e => e.PedidoVendaUuid);
                entity.Property(e => e.TotalVenda).HasColumnType("decimal(12,2)");
                entity.Property(e => e.TotalDescontos).HasColumnType("decimal(12,2)");
                entity.Property(e => e.TotalAcrescimos).HasColumnType("decimal(12,2)");
                entity.Property(e => e.ValorLiquido).HasColumnType("decimal(12,2)");

                entity.HasIndex(e => e.UsuarioUuid);
                entity.HasIndex(e => e.NrPedidoExterno).HasDatabaseName("idx_pedidos_venda_nr_externo");
                entity.HasIndex(e => e.DataEmissao);
                entity.HasIndex(e => e.ContasPRUuid);

                entity.HasOne(e => e.Entidade)
                      .WithMany()
                      .HasForeignKey(e => e.EntidadeUuid)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Intermediario)
                      .WithMany()
                      .HasForeignKey(e => e.IntermediarioUuid)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Categoria)
                      .WithMany()
                      .HasForeignKey(e => e.CategoriaUuid)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.ContaCorrente)
                      .WithMany()
                      .HasForeignKey(e => e.ContaUuid)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.ContaPR)
                      .WithMany()
                      .HasForeignKey(e => e.ContasPRUuid)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<PedidoVendaItem>(entity =>
            {
                entity.ToTable("pedidos_venda_itens");
                entity.HasKey(e => e.PedidoVendaItemUuid);
                entity.Property(e => e.Quantidade).HasColumnType("decimal(12,3)");
                entity.Property(e => e.ValorVenda).HasColumnType("decimal(12,2)");
                entity.Property(e => e.Descontos).HasColumnType("decimal(12,2)");
                entity.Property(e => e.Acrescimos).HasColumnType("decimal(12,2)");
                entity.Property(e => e.ValorLiquido).HasColumnType("decimal(12,2)");

                entity.HasIndex(e => e.PedidoVendaUuid);
                entity.HasIndex(e => e.ProdutoUuid);

                entity.HasOne(e => e.PedidoVenda)
                      .WithMany(p => p.Itens)
                      .HasForeignKey(e => e.PedidoVendaUuid)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Produto)
                      .WithMany()
                      .HasForeignKey(e => e.ProdutoUuid)
                      .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}