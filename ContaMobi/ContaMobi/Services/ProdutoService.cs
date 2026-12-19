using ContaMobi.Data;
using ContaMobi.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ContaMobi.Services
{
    public class ResultadoImportacaoProdutosTexto
    {
        public int TotalEncontrados { get; set; }
        public int Importados { get; set; }
        public int IgnoradosJaExistentes { get; set; }
    }

    public static class ProdutoService
    {
        private static readonly CultureInfo _culturaPtBr = new("pt-BR");

        public static void GarantirTabelasProdutos()
        {
            using var db = new AppDbContext();

            db.Database.ExecuteSqlRaw(@"
                CREATE TABLE IF NOT EXISTS categorias_produtos (
                    categoriaprouuid TEXT PRIMARY KEY NOT NULL,
                    usuariouuid TEXT NOT NULL,
                    descricao TEXT NOT NULL
                );");

            // Se a tabela já existia no SQLite antes da inclusão de usuariouuid, adiciona a coluna
            if (!ColunaExiste(db, "categorias_produtos", "usuariouuid"))
            {
                db.Database.ExecuteSqlRaw(@"
                    ALTER TABLE categorias_produtos
                    ADD COLUMN usuariouuid TEXT NOT NULL DEFAULT '';");

                string userLocal = ObterUsuarioUuidLocal(db);
                if (!string.IsNullOrWhiteSpace(userLocal))
                {
                    db.Database.ExecuteSqlRaw(
                        "UPDATE categorias_produtos SET usuariouuid = {0} WHERE usuariouuid = '' OR usuariouuid IS NULL;",
                        userLocal);
                }
            }

            db.Database.ExecuteSqlRaw(@"
                CREATE INDEX IF NOT EXISTS idx_categorias_produtos_usuario
                ON categorias_produtos (usuariouuid);");

            db.Database.ExecuteSqlRaw(@"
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
                );");

            // Se a tabela produtos já existia sem a coluna valor_venda, adiciona automaticamente
            if (!ColunaExiste(db, "produtos", "valor_venda"))
            {
                db.Database.ExecuteSqlRaw(@"
                    ALTER TABLE produtos
                    ADD COLUMN valor_venda NUMERIC(12, 2) NOT NULL DEFAULT 0.00;");
            }

            db.Database.ExecuteSqlRaw(@"
                CREATE UNIQUE INDEX IF NOT EXISTS uq_produtos_codigo_interno
                ON produtos (codigo_interno)
                WHERE codigo_interno IS NOT NULL AND TRIM(codigo_interno) <> '';");

            db.Database.ExecuteSqlRaw(@"
                CREATE UNIQUE INDEX IF NOT EXISTS uq_produtos_codigo_externo
                ON produtos (codigo_externo)
                WHERE codigo_externo IS NOT NULL AND TRIM(codigo_externo) <> '';");

            db.Database.ExecuteSqlRaw(@"
                CREATE INDEX IF NOT EXISTS idx_produtos_codigo_barras
                ON produtos (codigo_barras);");
        }

        private static bool ColunaExiste(AppDbContext db, string tabela, string coluna)
        {
            var conn = db.Database.GetDbConnection();
            bool abriuAqui = conn.State != System.Data.ConnectionState.Open;
            if (abriuAqui) conn.Open();

            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"PRAGMA table_info({tabela});";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string nome = reader.GetString(1);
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
        // CATEGORIAS DE PRODUTOS
        // =====================================================================

        public static List<CategoriaProduto> ListarCategorias(string? busca = null)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();

            var lista = db.CategoriasProdutos
                .AsNoTracking()
                .OrderBy(c => c.Descricao)
                .ToList();

            if (!string.IsNullOrWhiteSpace(busca))
            {
                string termo = busca.Trim();
                lista = lista.Where(c =>
                    !string.IsNullOrWhiteSpace(c.Descricao) &&
                    c.Descricao.Contains(termo, StringComparison.OrdinalIgnoreCase)
                ).ToList();
            }

            return lista;
        }

        public static CategoriaProduto? ObterCategoriaPorUuid(string categoriaProUuid)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();
            return db.CategoriasProdutos
                .AsNoTracking()
                .FirstOrDefault(c => c.CategoriaProUuid == categoriaProUuid);
        }

        public static CategoriaProduto SalvarCategoria(string descricao, string? usuarioUuid = null)
        {
            GarantirTabelasProdutos();

            string desc = (descricao ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(desc))
                throw new InvalidOperationException("Informe a descrição da categoria.");

            using var db = new AppDbContext();

            var existente = db.CategoriasProdutos
                .AsNoTracking()
                .ToList()
                .FirstOrDefault(c => string.Equals(c.Descricao.Trim(), desc, StringComparison.OrdinalIgnoreCase));

            if (existente != null)
                return existente;

            string userEfetivo = !string.IsNullOrWhiteSpace(usuarioUuid)
                ? usuarioUuid
                : ObterUsuarioUuidLocal(db);

            var nova = new CategoriaProduto
            {
                CategoriaProUuid = Guid.NewGuid().ToString(),
                UsuarioUuid = userEfetivo,
                Descricao = desc
            };

            db.CategoriasProdutos.Add(nova);
            db.SaveChanges();
            return nova;
        }

        public static void SalvarCategoria(CategoriaProduto dados, bool ehEdicao)
        {
            GarantirTabelasProdutos();

            string desc = (dados.Descricao ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(desc))
                throw new InvalidOperationException("A descrição da categoria é obrigatória.");

            using var db = new AppDbContext();

            bool duplicada = db.CategoriasProdutos
                .AsNoTracking()
                .ToList()
                .Any(c => c.CategoriaProUuid != dados.CategoriaProUuid &&
                          string.Equals(c.Descricao.Trim(), desc, StringComparison.OrdinalIgnoreCase));

            if (duplicada)
                throw new InvalidOperationException($"Já existe uma categoria cadastrada com a descrição '{desc}'.");

            string userEfetivo = !string.IsNullOrWhiteSpace(dados.UsuarioUuid)
                ? dados.UsuarioUuid
                : ObterUsuarioUuidLocal(db);

            if (ehEdicao)
            {
                var existente = db.CategoriasProdutos.FirstOrDefault(c => c.CategoriaProUuid == dados.CategoriaProUuid);
                if (existente == null)
                    throw new InvalidOperationException("Categoria não encontrada para edição.");

                existente.Descricao = desc;
                if (string.IsNullOrWhiteSpace(existente.UsuarioUuid))
                    existente.UsuarioUuid = userEfetivo;
            }
            else
            {
                var nova = new CategoriaProduto
                {
                    CategoriaProUuid = string.IsNullOrWhiteSpace(dados.CategoriaProUuid)
                        ? Guid.NewGuid().ToString()
                        : dados.CategoriaProUuid,
                    UsuarioUuid = userEfetivo,
                    Descricao = desc
                };

                db.CategoriasProdutos.Add(nova);
            }

            db.SaveChanges();
        }

        public static int ContarProdutosNaCategoria(string categoriaProUuid)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();
            return db.Produtos
                .AsNoTracking()
                .Count(p => p.CategoriaProUuid == categoriaProUuid);
        }

        public static void ExcluirCategoria(string categoriaProUuid)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();

            var categoria = db.CategoriasProdutos.FirstOrDefault(c => c.CategoriaProUuid == categoriaProUuid);
            if (categoria == null)
                return;

            var produtosVinculados = db.Produtos
                .Where(p => p.CategoriaProUuid == categoriaProUuid)
                .ToList();

            foreach (var prod in produtosVinculados)
            {
                prod.CategoriaProUuid = null;
            }

            db.CategoriasProdutos.Remove(categoria);
            db.SaveChanges();
        }

        // =====================================================================
        // PRODUTOS
        // =====================================================================

        public static List<Produto> ListarProdutos(string? categoriaProUuid = null, string? busca = null)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();

            var query = db.Produtos
                .AsNoTracking()
                .Include(p => p.CategoriaProduto)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(categoriaProUuid))
                query = query.Where(p => p.CategoriaProUuid == categoriaProUuid);

            var lista = query
                .OrderBy(p => p.Descricao)
                .ToList();

            if (!string.IsNullOrWhiteSpace(busca))
            {
                string termo = busca.Trim();
                lista = lista.Where(p =>
                    (!string.IsNullOrWhiteSpace(p.Descricao) && p.Descricao.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.CodigoInterno) && p.CodigoInterno.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.CodigoExterno) && p.CodigoExterno.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.CodigoBarras) && p.CodigoBarras.Contains(termo, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(p.NomeCategoria) && p.NomeCategoria.Contains(termo, StringComparison.OrdinalIgnoreCase))
                ).ToList();
            }

            return lista;
        }

        public static Produto? ObterPorUuid(string produtoUuid)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();
            return db.Produtos
                .AsNoTracking()
                .Include(p => p.CategoriaProduto)
                .FirstOrDefault(p => p.ProdutoUuid == produtoUuid);
        }

        public static void SalvarProduto(Produto dados, bool ehEdicao)
        {
            GarantirTabelasProdutos();

            string descricao = (dados.Descricao ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(descricao))
                throw new InvalidOperationException("A descrição do produto é obrigatória.");
            if (descricao.Length > 120)
                throw new InvalidOperationException("A descrição deve ter no máximo 120 caracteres.");

            string? codInterno = string.IsNullOrWhiteSpace(dados.CodigoInterno) ? null : dados.CodigoInterno.Trim();
            if (codInterno != null && codInterno.Length > 20)
                throw new InvalidOperationException("O Código Interno deve ter no máximo 20 caracteres.");

            string? codExterno = string.IsNullOrWhiteSpace(dados.CodigoExterno) ? null : dados.CodigoExterno.Trim();
            if (codExterno != null && codExterno.Length > 20)
                throw new InvalidOperationException("O Código Externo deve ter no máximo 20 caracteres.");

            string? codBarras = string.IsNullOrWhiteSpace(dados.CodigoBarras) ? null : dados.CodigoBarras.Trim();

            using var db = new AppDbContext();

            if (codInterno != null)
            {
                bool internoDuplicado = db.Produtos
                    .AsNoTracking()
                    .Any(p => p.ProdutoUuid != dados.ProdutoUuid &&
                              p.CodigoInterno != null &&
                              p.CodigoInterno.ToLower() == codInterno.ToLower());

                if (internoDuplicado)
                    throw new InvalidOperationException($"Já existe outro produto cadastrado com o Código Interno '{codInterno}'.");
            }

            if (codExterno != null)
            {
                bool externoDuplicado = db.Produtos
                    .AsNoTracking()
                    .Any(p => p.ProdutoUuid != dados.ProdutoUuid &&
                              p.CodigoExterno != null &&
                              p.CodigoExterno.ToLower() == codExterno.ToLower());

                if (externoDuplicado)
                    throw new InvalidOperationException($"Já existe outro produto cadastrado com o Código Externo '{codExterno}'.");
            }

            string userEfetivo = !string.IsNullOrWhiteSpace(dados.UsuarioUuid)
                ? dados.UsuarioUuid
                : ObterUsuarioUuidLocal(db);

            if (ehEdicao)
            {
                var existente = db.Produtos.FirstOrDefault(p => p.ProdutoUuid == dados.ProdutoUuid);
                if (existente == null)
                    throw new InvalidOperationException("Produto não encontrado para edição.");

                existente.CategoriaProUuid = string.IsNullOrWhiteSpace(dados.CategoriaProUuid) ? null : dados.CategoriaProUuid;
                existente.CodigoBarras = codBarras;
                existente.CodigoInterno = codInterno;
                existente.CodigoExterno = codExterno;
                existente.Descricao = descricao;
                existente.ValorCompra = Math.Round(dados.ValorCompra, 2, MidpointRounding.AwayFromZero);
                existente.ValorVenda = Math.Round(dados.ValorVenda, 2, MidpointRounding.AwayFromZero);
                existente.ValorLiquido = Math.Round(dados.ValorLiquido, 2, MidpointRounding.AwayFromZero);
                existente.DataUpdate = dados.DataUpdate == default ? DateTime.Today : dados.DataUpdate.Date;
            }
            else
            {
                var novo = new Produto
                {
                    ProdutoUuid = string.IsNullOrWhiteSpace(dados.ProdutoUuid) ? Guid.NewGuid().ToString() : dados.ProdutoUuid,
                    UsuarioUuid = userEfetivo,
                    CategoriaProUuid = string.IsNullOrWhiteSpace(dados.CategoriaProUuid) ? null : dados.CategoriaProUuid,
                    CodigoBarras = codBarras,
                    CodigoInterno = codInterno,
                    CodigoExterno = codExterno,
                    Descricao = descricao,
                    ValorCompra = Math.Round(dados.ValorCompra, 2, MidpointRounding.AwayFromZero),
                    ValorVenda = Math.Round(dados.ValorVenda, 2, MidpointRounding.AwayFromZero),
                    ValorLiquido = Math.Round(dados.ValorLiquido, 2, MidpointRounding.AwayFromZero),
                    DataUpdate = dados.DataUpdate == default ? DateTime.Today : dados.DataUpdate.Date
                };

                db.Produtos.Add(novo);
            }

            db.SaveChanges();
        }

        public static void ExcluirProduto(string produtoUuid)
        {
            GarantirTabelasProdutos();
            using var db = new AppDbContext();
            var produto = db.Produtos.FirstOrDefault(p => p.ProdutoUuid == produtoUuid);
            if (produto == null)
                return;

            db.Produtos.Remove(produto);
            db.SaveChanges();
        }

        // =====================================================================
        // IMPORTAÇÃO DE PRODUTOS VIA TEXTO (BLOCOS DA SHOPEE)
        // =====================================================================

        public static ResultadoImportacaoProdutosTexto ImportarProdutosTextoShopee(
            string textoBruto,
            string categoriaProUuid,
            string? usuarioUuid = null)
        {
            GarantirTabelasProdutos();

            if (string.IsNullOrWhiteSpace(textoBruto))
                throw new InvalidOperationException("O texto de importação está vazio.");

            var linhas = textoBruto
                .Replace("\r\n", "\n")
                .Split('\n')
                .Select(l => l.Trim())
                .ToList();

            using var db = new AppDbContext();
            string userEfetivo = !string.IsNullOrWhiteSpace(usuarioUuid)
                ? usuarioUuid
                : ObterUsuarioUuidLocal(db);

            var internosExistentes = new HashSet<string>(
                db.Produtos.AsNoTracking()
                    .Where(p => p.CodigoInterno != null && p.CodigoInterno != "")
                    .Select(p => p.CodigoInterno!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            var externosExistentes = new HashSet<string>(
                db.Produtos.AsNoTracking()
                    .Where(p => p.CodigoExterno != null && p.CodigoExterno != "")
                    .Select(p => p.CodigoExterno!.Trim())
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

            var resultado = new ResultadoImportacaoProdutosTexto();

            for (int i = 0; i < linhas.Count; i++)
            {
                if (!linhas[i].StartsWith("SKU principal:", StringComparison.OrdinalIgnoreCase))
                    continue;

                resultado.TotalEncontrados++;

                string skuBruto = linhas[i].Substring("SKU principal:".Length).Trim();
                string? codInterno = (string.IsNullOrWhiteSpace(skuBruto) || skuBruto == "-") ? null : skuBruto;
                if (codInterno != null && codInterno.Length > 20)
                    codInterno = codInterno.Substring(0, 20);

                // Volta para localizar o título imediatamente anterior (pulando linhas em branco)
                int j = i - 1;
                while (j >= 0 && string.IsNullOrWhiteSpace(linhas[j]))
                    j--;

                string descricao = j >= 0 ? linhas[j] : string.Empty;
                if (descricao.Length > 120)
                    descricao = descricao.Substring(0, 120);

                // Avança até o próximo SKU principal buscando ID do Item e o primeiro R$
                string? codExterno = null;
                decimal valorVenda = 0m;

                int k = i + 1;
                while (k < linhas.Count && !linhas[k].StartsWith("SKU principal:", StringComparison.OrdinalIgnoreCase))
                {
                    if (codExterno == null && linhas[k].StartsWith("ID do Item:", StringComparison.OrdinalIgnoreCase))
                    {
                        string id = linhas[k].Substring("ID do Item:".Length).Trim();
                        codExterno = id.Length > 20 ? id.Substring(0, 20) : id;
                    }
                    else if (valorVenda == 0m && linhas[k].StartsWith("R$", StringComparison.OrdinalIgnoreCase))
                    {
                        string num = linhas[k].Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
                        if (decimal.TryParse(num, NumberStyles.Any, _culturaPtBr, out decimal v))
                            valorVenda = Math.Round(v, 2, MidpointRounding.AwayFromZero);
                    }
                    k++;
                }

                if (string.IsNullOrWhiteSpace(descricao))
                    continue;

                if (!string.IsNullOrWhiteSpace(codExterno) && externosExistentes.Contains(codExterno))
                {
                    resultado.IgnoradosJaExistentes++;
                    continue;
                }

                // Se o código interno já existir, gera sufixo incremental para não violar UNIQUE
                if (!string.IsNullOrWhiteSpace(codInterno) && internosExistentes.Contains(codInterno))
                {
                    int seq = 2;
                    string candidato;
                    do
                    {
                        string sufixo = $"_{seq++}";
                        string baseCod = codInterno.Length + sufixo.Length > 20
                            ? codInterno.Substring(0, 20 - sufixo.Length)
                            : codInterno;
                        candidato = baseCod + sufixo;
                    }
                    while (internosExistentes.Contains(candidato));
                    codInterno = candidato;
                }

                db.Produtos.Add(new Produto
                {
                    ProdutoUuid = Guid.NewGuid().ToString(),
                    UsuarioUuid = userEfetivo,
                    CategoriaProUuid = string.IsNullOrWhiteSpace(categoriaProUuid) ? null : categoriaProUuid,
                    CodigoBarras = null,
                    CodigoInterno = codInterno,
                    CodigoExterno = codExterno,
                    Descricao = descricao,
                    ValorCompra = 0m,
                    ValorVenda = valorVenda,
                    ValorLiquido = 0m,
                    DataUpdate = DateTime.Today
                });

                if (!string.IsNullOrWhiteSpace(codInterno)) internosExistentes.Add(codInterno);
                if (!string.IsNullOrWhiteSpace(codExterno)) externosExistentes.Add(codExterno);
                resultado.Importados++;
            }

            db.SaveChanges();
            return resultado;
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