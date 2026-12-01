using ContaMobi.Models;
using ContaMobi.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ContaMobi.Data
{
    public static class InicializacaoUsuarioService
    {
        private record GrupoPlanoContasPadrao(string Tipo, string NomeGrupo, string[] Subcategorias);

        /// <summary>
        /// Edite esta lista para definir o Plano de Contas padrão de cada novo usuário.
        /// Tipo: "C" = Receita (Crédito) | "D" = Despesa (Débito)
        /// </summary>
        private static readonly List<GrupoPlanoContasPadrao> _planoContasPadrao = new()
        {
            // ================= RECEITAS (C) =================
            new("C", "Salário e Rendimentos", new[]
            {
                "Salário / Pró-Labore",
                "13º Salário / Férias",
                "Bônus / Comissões",
                "Serviços / Freelance"
            }),
            new("C", "Investimentos e Outras Receitas", new[]
            {
                "Rendimentos / Dividendos",
                "Aluguéis Recebidos",
                "Reembolsos",
                "Outras Receitas"
            }),

            // ================= DESPESAS (D) =================
            new("D", "Moradia", new[]
            {
                "Aluguel / Financiamento",
                "Condomínio",
                "Energia Elétrica",
                "Água e Saneamento",
                "Internet / TV / Telefone",
                "Manutenção Residencial"
            }),
            new("D", "Alimentação", new[]
            {
                "Supermercado",
                "Padaria / Açougue / Feira",
                "Restaurantes e Delivery"
            }),
            new("D", "Transporte", new[]
            {
                "Combustível",
                "Manutenção Veículo",
                "Seguro / IPVA / Licenciamento",
                "Estacionamento / Pedágio",
                "Transporte por App / Ônibus"
            }),
            new("D", "Saúde", new[]
            {
                "Plano de Saúde",
                "Farmácia / Medicamentos",
                "Consultas e Exames"
            }),
            new("D", "Educação e Lazer", new[]
            {
                "Cursos / Mensalidades",
                "Assinaturas e Streaming",
                "Viagens e Passeios",
                "Lazer e Entretenimento"
            }),
            new("D", "Despesas Financeiras e Pessoais", new[]
            {
                "Vestuário e Calçados",
                "Cuidados Pessoais",
                "Tarifas Bancárias / Juros",
                "Impostos e Taxas",
                "Outras Despesas"
            })
        };

        /// <summary>
        /// Isola o banco SQLite para o usuário autenticado, garante estrutura de tabelas
        /// e aplica os dados padrão (Bancos + Plano de Contas) caso seja um usuário novo.
        /// </summary>
        public static async Task PrepararAmbienteUsuarioAsync(string usuarioUuid)
        {
            if (string.IsNullOrWhiteSpace(usuarioUuid))
                return;

            string uid = usuarioUuid.Trim();

            // 1. Aponta o AppDbContext para contamobi_{uid}.db
            AppDbContext.DefinirUsuarioAtual(uid);

            // 2. Migra dados do contamobi.db antigo apenas se pertencerem a este usuário
            AppDbContext.MigrarBancoLegadoSePertencerAoUsuario(uid);

            // 3. Cria o arquivo .db e garante tabelas e colunas extras
            using (var db = new AppDbContext())
            {
                db.Database.EnsureCreated();
                db.GarantirColunasAtualizadas();
            }

            TransferenciaService.GarantirEstruturaTransferencia();
            ContasPRService.GarantirTabelasCriadas();
            ContasPRBaixaService.GarantirColunasBaixa();
            OrcamentoService.GarantirTabelaCriada();
            CartaoCreditoCadastroService.GarantirEstruturaCartoes();

            // 4. Popula o Plano de Contas padrão se o usuário ainda não tiver categorias
            PopularPlanoContasPadraoSeVazio(uid);

            // 5. Popula a tabela de Bancos se estiver vazia
            await BancoSyncService.SincronizarBancosSeVazioAsync();
        }

        private static void PopularPlanoContasPadraoSeVazio(string usuarioUuid)
        {
            using var db = new AppDbContext();

            bool jaPossuiCategorias = db.Categorias.Any(c =>
                c.CategoriaUuid != TransferenciaService.CategoriaTransferenciaUuid);

            if (jaPossuiCategorias)
                return;

            DateTime agoraUtc = DateTime.UtcNow;

            foreach (var grupo in _planoContasPadrao)
            {
                string paiUuid = Guid.NewGuid().ToString();

                db.Categorias.Add(new Categoria
                {
                    CategoriaUuid = paiUuid,
                    UsuarioUuid = usuarioUuid,
                    PaiUuid = null,
                    Descricao = grupo.NomeGrupo,
                    Tipo = grupo.Tipo,
                    Nivel = 1,
                    AceitaLancamento = false,
                    CriadoEm = agoraUtc,
                    AtualizadoEm = agoraUtc
                });

                foreach (string sub in grupo.Subcategorias)
                {
                    db.Categorias.Add(new Categoria
                    {
                        CategoriaUuid = Guid.NewGuid().ToString(),
                        UsuarioUuid = usuarioUuid,
                        PaiUuid = paiUuid,
                        Descricao = sub,
                        Tipo = grupo.Tipo,
                        Nivel = 2,
                        AceitaLancamento = true,
                        CriadoEm = agoraUtc,
                        AtualizadoEm = agoraUtc
                    });
                }
            }

            db.SaveChanges();
        }
    }
}