using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;

namespace ContaMobi.Models
{
    [Table("planos")]
    public class Plano
    {
        [Key]
        [MaxLength(36)]
        [Column("planouuid")]
        public string PlanoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(100)]
        [Column("nome")]
        public string Nome { get; set; } = string.Empty;

        [MaxLength(50)]
        [Column("codigo")]
        public string? Codigo { get; set; }

        [Column("valor", TypeName = "decimal(15,2)")]
        public decimal Valor { get; set; } = 0.00m;

        [Column("valor_anual_parcela", TypeName = "decimal(15,2)")]
        public decimal ValorAnualParcela { get; set; } = 0.00m;

        [Column("valor_anual_total", TypeName = "decimal(15,2)")]
        public decimal ValorAnualTotal { get; set; } = 0.00m;

        [Column("limite_transacoes")]
        public int? LimiteTransacoes { get; set; }

        [Column("limite_bancos")]
        public int? LimiteBancos { get; set; } = 3;

        [Column("limite_contas")]
        public int? LimiteContas { get; set; } = 3;

        [Column("limite_cartoes")]
        public int? LimiteCartoes { get; set; } = 0;

        [Column("acesso_contas_pagar")]
        public bool AcessoContasPagar { get; set; } = true;

        [Column("acesso_contas_receber")]
        public bool AcessoContasReceber { get; set; } = true;

        [Column("acesso_orcamento")]
        public bool AcessoOrcamento { get; set; } = false;

        [Column("acesso_fluxo_caixa")]
        public bool AcessoFluxoCaixa { get; set; } = false;

        [Column("ordem_exibicao")]
        public short OrdemExibicao { get; set; } = 1;

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [NotMapped]
        public string ValorMensalFormatado => Valor.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorAnualParcelaFormatado => ValorAnualParcela.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorAnualTotalFormatado => ValorAnualTotal.ToString("C2", new CultureInfo("pt-BR"));

        public override string ToString() => Nome ?? string.Empty;
    }

    [Table("usuarios")]
    public class Usuario
    {
        [Key]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("planouuid")]
        public string? PlanoUuid { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("email")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        [Column("nomecompleto")]
        public string NomeCompleto { get; set; } = string.Empty;

        [MaxLength(20)]
        [Column("cpf")]
        public string? Cpf { get; set; }

        [MaxLength(30)]
        [Column("celular")]
        public string? Celular { get; set; }

        [MaxLength(30)]
        [Column("sexo")]
        public string? Sexo { get; set; }

        [Column("datanascimento")]
        public DateTime? DataNascimento { get; set; }

        [Column("datavencimento")]
        public DateTime? DataVencimento { get; set; }

        [MaxLength(20)]
        [Column("ciclo_cobranca")]
        public string? CicloCobranca { get; set; } = "gratis";

        [MaxLength(100)]
        [Column("mp_payment_id")]
        public string? MpPaymentId { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [ForeignKey("PlanoUuid")]
        public virtual Plano? Plano { get; set; }

        [NotMapped]
        public bool AssinaturaVencida =>
            DataVencimento.HasValue &&
            DataVencimento.Value.Date < DateTime.Today &&
            !string.Equals(CicloCobranca, "gratis", StringComparison.OrdinalIgnoreCase);

        public override string ToString() => NomeCompleto ?? Email;
    }

    [Table("Bancos")]
    public class Banco
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        [Column("codigo_banco")]
        public int CodigoBanco { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("descricao_banco")]
        public string DescricaoBanco { get; set; } = string.Empty;

        [MaxLength(50)]
        [Column("telefone_sac")]
        public string? TelefoneSac { get; set; }

        [MaxLength(20)]
        [Column("codigo_ispb")]
        public string? CodigoIspb { get; set; }

        [MaxLength(255)]
        [Column("icone_url")]
        public string? IconeUrl { get; set; }

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        [MaxLength(36)]
        [Column("usuariouuid")]
        public string? UsuarioUuid { get; set; }

        public bool Ativo { get; set; } = true;

        [NotMapped]
        public string CodigoCompensacao
        {
            get => CodigoBanco.ToString();
            set
            {
                if (int.TryParse(value, out int cod))
                    CodigoBanco = cod;
            }
        }

        [NotMapped]
        public string Nome
        {
            get => DescricaoBanco;
            set => DescricaoBanco = value ?? string.Empty;
        }

        [NotMapped]
        public string? Apelido
        {
            get => DescricaoBanco;
            set { }
        }

        [NotMapped]
        public string ExibicaoFormatada => $"{CodigoBanco.ToString().PadLeft(3, '0')} - {DescricaoBanco}";

        [NotMapped]
        public string StatusTexto => Ativo ? "ATIVO" : "INATIVO";

        [NotMapped]
        public string StatusCor => Ativo ? "#00FF66" : "#FF5555";
    }

    [Table("Categorias")]
    public class Categoria
    {
        [Key]
        [MaxLength(36)]
        [Column("categoriauuid")]
        public string CategoriaUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("paiuuid")]
        public string? PaiUuid { get; set; }

        [Required]
        [MaxLength(100)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [Required]
        [MaxLength(1)]
        [Column("tipo")]
        public string Tipo { get; set; } = "D";

        [Column("nivel")]
        public short Nivel { get; set; } = 1;

        [Column("aceita_lancamento")]
        public bool AceitaLancamento { get; set; } = false;

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("atualizado_em")]
        public DateTime? AtualizadoEm { get; set; } = DateTime.UtcNow;

        [ForeignKey("PaiUuid")]
        public virtual Categoria? CategoriaPai { get; set; }

        public virtual ICollection<Categoria> Subcategorias { get; set; } = new List<Categoria>();

        [NotMapped]
        public string TipoDescricao => Tipo == "C" ? "RECEITA" : "DESPESA";

        [NotMapped]
        public string TipoCor => Tipo == "C" ? "#00FF66" : "#FF5555";

        [NotMapped]
        public string NivelDescricao => Nivel == 1 ? "PAI (GRUPO)" : "FILHO (SUB)";

        [NotMapped]
        public string DescricaoHierarquica => Nivel == 2 ? $"   └── {Descricao}" : $"[+] {Descricao}";

        [NotMapped]
        public string AceitaLancamentoTexto => AceitaLancamento ? "SIM" : "NÃO";

        [NotMapped]
        public string AceitaLancamentoCor => AceitaLancamento ? "#00FF66" : "#777777";

        [NotMapped]
        public bool EhPai => Nivel == 1;

        [NotMapped]
        public string PesoFonte => Nivel == 1 ? "Bold" : "Normal";

        public override string ToString() => Descricao ?? string.Empty;
    }

    [Table("ContasCorrentes")]
    public class ContaCorrente
    {
        [Key]
        [MaxLength(36)]
        [Column("contauuid")]
        public string ContaUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [Column("codigo_banco")]
        public int CodigoBanco { get; set; }

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [Column("data_criacao")]
        public DateTime DataCriacao { get; set; } = DateTime.Today;

        [Column("saldo_inicial", TypeName = "decimal(15,2)")]
        public decimal SaldoInicial { get; set; } = 0.00m;

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("CodigoBanco")]
        public virtual Banco? Banco { get; set; }

        [NotMapped]
        public string BancoFormatado => Banco != null ? $"{Banco.CodigoBanco.ToString().PadLeft(3, '0')} - {Banco.DescricaoBanco}" : $"BANCO #{CodigoBanco}";

        [NotMapped]
        public string SaldoFormatado => SaldoInicial.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string SaldoCor => SaldoInicial >= 0 ? "#00FF66" : "#FF5555";

        [NotMapped]
        public string DataCriacaoFormatada => DataCriacao.ToString("dd/MM/yyyy");
    }

    [Table("saldo_contas_correntes")]
    public class SaldoContaCorrente
    {
        [Key]
        [MaxLength(36)]
        [Column("saldoid")]
        public string SaldoId { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("contauuid")]
        public string ContaUuid { get; set; } = string.Empty;

        [Required]
        [Column("data")]
        public DateTime Data { get; set; }

        [Column("saldo_inicial", TypeName = "decimal(15,2)")]
        public decimal SaldoInicial { get; set; } = 0.00m;

        [Column("total_credito", TypeName = "decimal(15,2)")]
        public decimal TotalCredito { get; set; } = 0.00m;

        [Column("total_debito", TypeName = "decimal(15,2)")]
        public decimal TotalDebito { get; set; } = 0.00m;

        [Column("saldo_final", TypeName = "decimal(15,2)")]
        public decimal SaldoFinal { get; set; } = 0.00m;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("ContaUuid")]
        public virtual ContaCorrente? ContaCorrente { get; set; }
    }

    [Table("orcamentos")]
    public class Orcamento
    {
        [Key]
        [MaxLength(36)]
        [Column("orcamentouuid")]
        public string OrcamentoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("categoriauuid")]
        public string CategoriaUuid { get; set; } = string.Empty;

        [Required]
        [Column("ano")]
        public int Ano { get; set; }

        [Required]
        [Column("mes")]
        public int Mes { get; set; }

        [Column("valor_planejado", TypeName = "decimal(15,2)")]
        public decimal ValorPlanejado { get; set; } = 0.00m;

        [Column("valor_realizado", TypeName = "decimal(15,2)")]
        public decimal ValorRealizado { get; set; } = 0.00m;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("CategoriaUuid")]
        public virtual Categoria? Categoria { get; set; }
    }

    [Table("entidades")]
    public class Entidade
    {
        [Key]
        [MaxLength(36)]
        [Column("entidadeuuid")]
        public string EntidadeUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(30)]
        [Column("tipo_entidade")]
        public string TipoEntidade { get; set; } = "Cliente";

        [Required]
        [MaxLength(1)]
        [Column("tipo_pessoa")]
        public string TipoPessoa { get; set; } = "F";

        [Required]
        [MaxLength(150)]
        [Column("nome_razao")]
        public string NomeRazao { get; set; } = string.Empty;

        [MaxLength(20)]
        [Column("cpf_cnpj")]
        public string? CpfCnpj { get; set; }

        [MaxLength(20)]
        [Column("rg_ie")]
        public string? RgIe { get; set; }

        [MaxLength(10)]
        [Column("cep")]
        public string? Cep { get; set; }

        [MaxLength(150)]
        [Column("logradouro")]
        public string? Logradouro { get; set; }

        [MaxLength(20)]
        [Column("numero")]
        public string? Numero { get; set; }

        [MaxLength(50)]
        [Column("complemento")]
        public string? Complemento { get; set; }

        [MaxLength(100)]
        [Column("bairro")]
        public string? Bairro { get; set; }

        [MaxLength(100)]
        [Column("cidade")]
        public string? Cidade { get; set; }

        [MaxLength(2)]
        [Column("uf")]
        public string? Uf { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        public virtual ICollection<Contato> Contatos { get; set; } = new List<Contato>();

        [NotMapped]
        public string TipoPessoaDescricao => TipoPessoa == "J" ? "PJ" : "PF";

        [NotMapped]
        public string DocumentoFormatado => string.IsNullOrWhiteSpace(CpfCnpj) ? "-" : CpfCnpj;

        [NotMapped]
        public string CidadeUfFormatada => (!string.IsNullOrEmpty(Cidade) && !string.IsNullOrEmpty(Uf))
            ? $"{Cidade}/{Uf}"
            : (Cidade ?? Uf ?? "-");

        [NotMapped]
        public string TipoEntidadeBadge => $"[{TipoEntidade.ToUpper()}]";

        public override string ToString() => NomeRazao ?? string.Empty;
    }

    [Table("contatos")]
    public class Contato
    {
        [Key]
        [MaxLength(36)]
        [Column("contatouuid")]
        public string ContatoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("entidadeuuid")]
        public string EntidadeUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        [Column("nome_descricao")]
        public string NomeDescricao { get; set; } = string.Empty;

        [MaxLength(30)]
        [Column("fone")]
        public string? Fone { get; set; }

        [MaxLength(100)]
        [Column("email")]
        public string? Email { get; set; }

        [MaxLength(30)]
        [Column("whatsapp")]
        public string? Whatsapp { get; set; }

        [MaxLength(50)]
        [Column("telegram")]
        public string? Telegram { get; set; }

        [MaxLength(50)]
        [Column("instagram")]
        public string? Instagram { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("EntidadeUuid")]
        public virtual Entidade? Entidade { get; set; }

        [NotMapped]
        public string ResumoCanais
        {
            get
            {
                var canais = new List<string>();
                if (!string.IsNullOrWhiteSpace(Whatsapp)) canais.Add($"WA: {Whatsapp}");
                if (!string.IsNullOrWhiteSpace(Fone)) canais.Add($"TEL: {Fone}");
                if (!string.IsNullOrWhiteSpace(Email)) canais.Add(Email);
                if (!string.IsNullOrWhiteSpace(Telegram)) canais.Add($"TG: {Telegram}");
                if (!string.IsNullOrWhiteSpace(Instagram)) canais.Add($"IG: @{Instagram.Replace("@", "")}");

                return canais.Count > 0 ? string.Join(" | ", canais) : "(SEM CANAIS)";
            }
        }
    }

    [Table("lancamentos_contas")]
    public class LancamentoConta
    {
        [Key]
        [MaxLength(36)]
        [Column("lancamentouuid")]
        public string LancamentoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("contauuid")]
        public string ContaUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("categoriauuid")]
        public string CategoriaUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("entidadeuuid")]
        public string? EntidadeUuid { get; set; }

        [Required]
        [Column("data_lancamento")]
        public DateTime DataLancamento { get; set; } = DateTime.Today;

        [Required]
        [MaxLength(150)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [MaxLength(35)]
        [Column("numerodocumento")]
        public string? NumeroDocumento { get; set; }

        [Required]
        [MaxLength(1)]
        [Column("tipo")]
        public string Tipo { get; set; } = "D";

        [Column("valor", TypeName = "decimal(15,2)")]
        public decimal Valor { get; set; } = 0.00m;

        [Column("observacao")]
        public string? Observacao { get; set; }

        [Column("conciliado")]
        public bool Conciliado { get; set; } = true;

        [Column("data_conciliacao")]
        public DateTime? DataConciliacao { get; set; } = DateTime.Today;

        [MaxLength(36)]
        [Column("transferencia_uuid")]
        public string? TransferenciaUuid { get; set; }

        [NotMapped]
        public bool EhTransferencia => !string.IsNullOrWhiteSpace(TransferenciaUuid);

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("ContaUuid")]
        public virtual ContaCorrente? ContaCorrente { get; set; }

        [ForeignKey("CategoriaUuid")]
        public virtual Categoria? Categoria { get; set; }

        [ForeignKey("EntidadeUuid")]
        public virtual Entidade? Entidade { get; set; }

        [NotMapped]
        public string DescricaoConta => ContaCorrente?.Descricao ?? "-";

        [NotMapped]
        public string NumeroDocumentoFormatado => string.IsNullOrWhiteSpace(NumeroDocumento) ? "-" : NumeroDocumento;

        [NotMapped]
        public string DataLancamentoFormatada => DataLancamento.ToString("dd/MM/yyyy");

        [NotMapped]
        public string NomeCategoria => Categoria?.Descricao ?? "-";

        [NotMapped]
        public bool Conferido { get; set; } = false;

        [NotMapped]
        public string ValorFormatado
        {
            get
            {
                var cultura = new CultureInfo("pt-BR");
                decimal v = Math.Abs(Valor);
                return Tipo == "D" ? $"- {v.ToString("C2", cultura)}" : v.ToString("C2", cultura);
            }
        }

        [NotMapped]
        public string ValorCor => Tipo == "C" ? "#3399FF" : "#FF5555";

        [NotMapped]
        public string ConciliadoSN => Conciliado ? "S" : "N";

        [NotMapped]
        public string ConciliadoCor => Conciliado ? "#00FF66" : "#FFAA00";

        [NotMapped]
        public decimal SaldoAposLancamento { get; set; }

        [NotMapped]
        public string SaldoAposFormatado => SaldoAposLancamento.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string SaldoAposCor => SaldoAposLancamento >= 0 ? "#00FF66" : "#FF5555";
    }

    [Table("contas_pr")]
    public class ContaPR
    {
        [Key]
        [MaxLength(36)]
        [Column("contaspruuid")]
        public string ContasPRUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("loteuuid")]
        public string LoteUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(1)]
        [Column("tipo")]
        public string Tipo { get; set; } = "P";

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("contauuid")]
        public string? ContaUuid { get; set; }

        [Required]
        [MaxLength(36)]
        [Column("categoriauuid")]
        public string CategoriaUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("entidadeuuid")]
        public string? EntidadeUuid { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [MaxLength(35)]
        [Column("numerodocumento")]
        public string? NumeroDocumento { get; set; }

        [Required]
        [Column("data_lancamento")]
        public DateTime DataLancamento { get; set; } = DateTime.Today;

        [Required]
        [Column("data_vencimento")]
        public DateTime DataVencimento { get; set; } = DateTime.Today;

        [Column("valor_base", TypeName = "decimal(15,2)")]
        public decimal ValorBase { get; set; } = 0.00m;

        [Required]
        [MaxLength(1)]
        [Column("modo_parcelamento")]
        public string ModoParcelamento { get; set; } = "R";

        [Column("numero_parcela")]
        public int NumeroParcela { get; set; } = 1;

        [Column("total_parcelas")]
        public int TotalParcelas { get; set; } = 1;

        [Column("intervalo_dias")]
        public int IntervaloDias { get; set; } = 30;

        [Column("valor", TypeName = "decimal(15,2)")]
        public decimal Valor { get; set; } = 0.00m;

        [Column("multa", TypeName = "decimal(15,2)")]
        public decimal Multa { get; set; } = 0.00m;

        [Column("juro", TypeName = "decimal(15,2)")]
        public decimal Juro { get; set; } = 0.00m;

        [Column("acrescimo", TypeName = "decimal(15,2)")]
        public decimal Acrescimo { get; set; } = 0.00m;

        [Column("desconto", TypeName = "decimal(15,2)")]
        public decimal Desconto { get; set; } = 0.00m;

        [Column("valor_pago", TypeName = "decimal(15,2)")]
        public decimal ValorPago { get; set; } = 0.00m;

        [Column("data_pagamento")]
        public DateTime? DataPagamento { get; set; }

        [MaxLength(36)]
        [Column("lancamento_baixa_uuid")]
        public string? LancamentoBaixaUuid { get; set; }

        [MaxLength(36)]
        [Column("conta_sobra_uuid")]
        public string? ContaSobraUuid { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("ContaUuid")]
        public virtual ContaCorrente? ContaCorrente { get; set; }

        [ForeignKey("CategoriaUuid")]
        public virtual Categoria? Categoria { get; set; }

        [ForeignKey("EntidadeUuid")]
        public virtual Entidade? Entidade { get; set; }

        [NotMapped]
        public string DescricaoConta => ContaCorrente?.Descricao ?? "-";

        [NotMapped]
        public string NumeroDocumentoFormatado => string.IsNullOrWhiteSpace(NumeroDocumento) ? "-" : NumeroDocumento;

        [NotMapped]
        public string NomeCategoria => Categoria?.Descricao ?? "-";

        [NotMapped]
        public string NomeEntidade => Entidade?.NomeRazao ?? "-";

        [NotMapped]
        public string DataLancamentoFormatada => DataLancamento.ToString("dd/MM/yyyy");

        [NotMapped]
        public string DataVencimentoFormatada => DataVencimento.ToString("dd/MM/yyyy");

        [NotMapped]
        public string DataPagamentoFormatada => DataPagamento.HasValue ? DataPagamento.Value.ToString("dd/MM/yyyy") : "-";

        [NotMapped]
        public string ParcelaFormatada => $"{NumeroParcela:D2}/{TotalParcelas:D2}";

        [NotMapped]
        public decimal ValorTotalComEncargos => Math.Max(0m, Valor + Multa + Juro + Acrescimo - Desconto);

        [NotMapped]
        public string ValorFormatado => Valor.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string EncargosFormatado => (Multa + Juro + Acrescimo - Desconto).ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorPagoFormatado => ValorPago.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public bool EstaQuitado => DataPagamento.HasValue || ValorPago > 0m;

        [NotMapped]
        public bool PodeBaixar => !EstaQuitado;

        [NotMapped]
        public string StatusTexto
        {
            get
            {
                if (EstaQuitado)
                    return Tipo == "P" ? "PAGO" : "RECEBIDO";
                if (DataVencimento.Date < DateTime.Today)
                    return "VENCIDO";
                return "ABERTO";
            }
        }

        [NotMapped]
        public string StatusCor
        {
            get
            {
                if (EstaQuitado) return "#00FF66";
                if (DataVencimento.Date < DateTime.Today) return "#FF5555";
                return "#FFAA00";
            }
        }

        [NotMapped]
        public string ValorCor => Tipo == "R" ? "#3399FF" : "#FF5555";
    }

    [Table("contas_pr_parcelas")]
    public class ContaPRParcela
    {
        [Key]
        [MaxLength(36)]
        [Column("parcelauuid")]
        public string ParcelaUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("loteuuid")]
        public string LoteUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("contaspruuid")]
        public string ContasPRUuid { get; set; } = Guid.NewGuid().ToString();

        [Column("numero_parcela")]
        public int NumeroParcela { get; set; } = 1;

        [Column("total_parcelas")]
        public int TotalParcelas { get; set; } = 1;

        [Required]
        [MaxLength(1)]
        [Column("modo_parcelamento")]
        public string ModoParcelamento { get; set; } = "R";

        [Column("intervalo_dias")]
        public int IntervaloDias { get; set; } = 30;

        [Column("valor_base", TypeName = "decimal(15,2)")]
        public decimal ValorBase { get; set; } = 0.00m;

        [Column("data_vencimento")]
        public DateTime DataVencimento { get; set; } = DateTime.Today;

        [Column("valor_parcela", TypeName = "decimal(15,2)")]
        public decimal ValorParcela { get; set; } = 0.00m;

        [MaxLength(35)]
        [Column("numerodocumento")]
        public string? NumeroDocumento { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [NotMapped]
        public string NumeroFormatado => $"{NumeroParcela:D2}/{TotalParcelas:D2}";

        [NotMapped]
        public string DataVencimentoTexto { get; set; } = DateTime.Today.ToString("dd/MM/yyyy");

        [NotMapped]
        public string ValorParcelaTexto { get; set; } = "0,00";

        [NotMapped]
        public string DestaqueCor { get; set; } = "#00FF66";
    }

    // =========================================================================
    // MÓDULO DE CARTÕES DE CRÉDITO
    // =========================================================================

    [Table("bandeiras")]
    public class Bandeira
    {
        [Key]
        [MaxLength(36)]
        [Column("bandeirasuuid")]
        public string BandeiraUuid { get; set; } = Guid.NewGuid().ToString();

        [MaxLength(36)]
        [Column("usuariouuid")]
        public string? UsuarioUuid { get; set; }

        [Required]
        [MaxLength(80)]
        [Column("descricao_bandeira")]
        public string DescricaoBandeira { get; set; } = string.Empty;

        [MaxLength(255)]
        [Column("icone_bandeira")]
        public string? IconeBandeira { get; set; }

        [Column("ativo")]
        public bool Ativo { get; set; } = true;

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [NotMapped]
        public string IconeCaminhoResolvido
        {
            get
            {
                if (string.IsNullOrWhiteSpace(IconeBandeira))
                    return "ms-appx:///Assets/Bandeiras/cartao_padrao.png";

                if (IconeBandeira.StartsWith("ms-appx://", StringComparison.OrdinalIgnoreCase) ||
                    IconeBandeira.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    return IconeBandeira;

                string pastaLocal = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ContaMobi", "Bandeiras");

                return Path.Combine(pastaLocal, IconeBandeira);
            }
        }

        [NotMapped]
        public ImageSource? IconeSource
        {
            get
            {
                try
                {
                    string caminho = IconeCaminhoResolvido;
                    if (string.IsNullOrWhiteSpace(caminho))
                        return null;

                    if (caminho.StartsWith("ms-appx://", StringComparison.OrdinalIgnoreCase) ||
                        caminho.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        return new BitmapImage(new Uri(caminho));
                    }

                    if (File.Exists(caminho))
                    {
                        var bmp = new BitmapImage();
                        using (var fs = File.OpenRead(caminho))
                        using (var ras = fs.AsRandomAccessStream())
                        {
                            bmp.SetSource(ras);
                        }
                        return bmp;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ERRO ICONE BANDEIRA]: {ex.Message}");
                }

                return null;
            }
        }

        [NotMapped]
        public string StatusTexto => Ativo ? "ATIVO" : "INATIVO";

        [NotMapped]
        public string StatusCor => Ativo ? "#00FF66" : "#FF5555";

        public override string ToString() => DescricaoBandeira ?? string.Empty;
    }

    [Table("cartoes_credito")]
    public class CartaoCredito
    {
        [Key]
        [MaxLength(36)]
        [Column("cartaouuid")]
        public string CartaoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("bandeirauuid")]
        public string BandeiraUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("contauuid")]
        public string? ContaUuid { get; set; }

        [Required]
        [MaxLength(100)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [MaxLength(4)]
        [Column("ultimos_digitos")]
        public string? UltimosDigitos { get; set; }

        [Required]
        [Column("dia_fechamento")]
        public int DiaFechamento { get; set; } = 1;

        [Required]
        [Column("dia_vencimento")]
        public int DiaVencimento { get; set; } = 10;

        [Column("limite_total", TypeName = "decimal(15,2)")]
        public decimal LimiteTotal { get; set; } = 0.00m;

        [Column("limite_atual", TypeName = "decimal(15,2)")]
        public decimal LimiteAtual { get; set; } = 0.00m;

        [Column("taxa_juros_rotativo", TypeName = "decimal(15,4)")]
        public decimal TaxaJurosRotativo { get; set; } = 0.00m;

        [Required]
        [MaxLength(1)]
        [Column("tipo_taxa_juros")]
        public string TipoTaxaJuros { get; set; } = "M";

        [MaxLength(10)]
        [Column("cor_hex")]
        public string CorHex { get; set; } = "#008552";

        [Column("ativo")]
        public bool Ativo { get; set; } = true;

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("BandeiraUuid")]
        public virtual Bandeira? Bandeira { get; set; }

        [ForeignKey("ContaUuid")]
        public virtual ContaCorrente? ContaCorrente { get; set; }

        public virtual ICollection<FaturaCartao> Faturas { get; set; } = new List<FaturaCartao>();

        [NotMapped]
        public string NomeExibicao => string.IsNullOrWhiteSpace(UltimosDigitos)
            ? Descricao
            : $"{Descricao} (•••• {UltimosDigitos})";

        [NotMapped]
        public string NomeBandeira => Bandeira?.DescricaoBandeira ?? "-";

        [NotMapped]
        public ImageSource? IconeBandeiraSource => Bandeira?.IconeSource;

        [NotMapped]
        public decimal LimiteUtilizado => Math.Max(0m, LimiteTotal - LimiteAtual);

        [NotMapped]
        public double PercentualUtilizado => LimiteTotal > 0m
            ? Math.Min(100.0, (double)(LimiteUtilizado / LimiteTotal) * 100.0)
            : 0.0;

        [NotMapped]
        public string LimiteTotalFormatado => LimiteTotal.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string LimiteAtualFormatado => LimiteAtual.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string LimiteUtilizadoFormatado => LimiteUtilizado.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string LimiteAtualCor => LimiteAtual > 0m ? "#00FF66" : "#FF5555";

        [NotMapped]
        public decimal TaxaMensalEfetivaDecimal
        {
            get
            {
                if (TaxaJurosRotativo <= 0m)
                    return 0m;

                if (string.Equals(TipoTaxaJuros, "A", StringComparison.OrdinalIgnoreCase))
                {
                    double baseAnual = 1.0 + (double)(TaxaJurosRotativo / 100m);
                    double mensal = Math.Pow(baseAnual, 1.0 / 12.0) - 1.0;
                    return (decimal)mensal;
                }

                return TaxaJurosRotativo / 100m;
            }
        }

        [NotMapped]
        public decimal TaxaMensalEfetivaPercentual => TaxaMensalEfetivaDecimal * 100m;

        [NotMapped]
        public string JurosRotativoFormatado
        {
            get
            {
                if (TaxaJurosRotativo <= 0m)
                    return "0,00% a.m.";

                string unidade = string.Equals(TipoTaxaJuros, "A", StringComparison.OrdinalIgnoreCase)
                    ? "a.a."
                    : "a.m.";

                return $"{TaxaJurosRotativo.ToString("N2", new CultureInfo("pt-BR"))}% {unidade}";
            }
        }

        [NotMapped]
        public string CicloFormatado => $"Fecha dia {DiaFechamento:D2} • Vence dia {DiaVencimento:D2}";

        [NotMapped]
        public string StatusTexto => Ativo ? "ATIVO" : "INATIVO";

        [NotMapped]
        public string StatusCor => Ativo ? "#00FF66" : "#FF5555";

        public override string ToString() => NomeExibicao;
    }

    [Table("faturas_cartao")]
    public class FaturaCartao
    {
        [Key]
        [MaxLength(36)]
        [Column("faturauuid")]
        public string FaturaUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("cartaouuid")]
        public string CartaoUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(7)]
        [Column("mesano_fatura")]
        public string MesAnoFatura { get; set; } = DateTime.Today.ToString("yyyy-MM");

        [Required]
        [Column("data_fechamento")]
        public DateTime DataFechamento { get; set; }

        [Required]
        [Column("vencimento_fatura")]
        public DateTime VencimentoFatura { get; set; }

        [Column("total_fatura", TypeName = "decimal(15,2)")]
        public decimal TotalFatura { get; set; } = 0.00m;

        [Column("total_pago", TypeName = "decimal(15,2)")]
        public decimal TotalPago { get; set; } = 0.00m;

        [Column("saldo_fatura", TypeName = "decimal(15,2)")]
        public decimal SaldoFatura { get; set; } = 0.00m;

        [Required]
        [MaxLength(15)]
        [Column("status_fatura")]
        public string StatusFatura { get; set; } = "ABERTA";

        [Column("data_pagamento")]
        public DateTime? DataPagamento { get; set; }

        [MaxLength(36)]
        [Column("lancamento_pagamento_uuid")]
        public string? LancamentoPagamentoUuid { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("CartaoUuid")]
        public virtual CartaoCredito? CartaoCredito { get; set; }

        public virtual ICollection<LancamentoCartao> Lancamentos { get; set; } = new List<LancamentoCartao>();

        [NotMapped]
        public string CompetenciaFormatada
        {
            get
            {
                if (DateTime.TryParseExact(MesAnoFatura + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                {
                    var cultura = new CultureInfo("pt-BR");
                    return $"{dt.Month:D2}/{dt.Year:D4} - {dt.ToString("MMMM", cultura).ToUpperInvariant()}";
                }
                return MesAnoFatura;
            }
        }

        [NotMapped]
        public string VencimentoFormatado => VencimentoFatura.ToString("dd/MM/yyyy");

        [NotMapped]
        public string TotalFaturaFormatado => TotalFatura.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string TotalPagoFormatado => TotalPago.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string SaldoFaturaFormatado => SaldoFatura.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public bool EstaPaga => StatusFatura == "PAGA" || (TotalFatura > 0m && SaldoFatura <= 0m);

        [NotMapped]
        public bool PodePagar => !EstaPaga && SaldoFatura > 0m;

        [NotMapped]
        public string StatusCor => StatusFatura switch
        {
            "PAGA" => "#00FF66",
            "FECHADA" => VencimentoFatura.Date < DateTime.Today ? "#FF5555" : "#FFAA00",
            "PARCIAL" => "#FFAA00",
            _ => "#3399FF"
        };
    }

    [Table("lancamentos_cartao")]
    public class LancamentoCartao
    {
        [Key]
        [MaxLength(36)]
        [Column("lancamentocartaouuid")]
        public string LancamentoCartaoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("cartaouuid")]
        public string CartaoUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("faturauuid")]
        public string FaturaUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("categoriauuid")]
        public string CategoriaUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("entidadeuuid")]
        public string? EntidadeUuid { get; set; }

        [Required]
        [MaxLength(36)]
        [Column("grupo_parcelamento_uuid")]
        public string GrupoParcelamentoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [Column("data_lancamento")]
        public DateTime DataLancamento { get; set; } = DateTime.Today;

        [Required]
        [MaxLength(150)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [Column("valor_parcela", TypeName = "decimal(15,2)")]
        public decimal ValorParcela { get; set; } = 0.00m;

        [Column("nr_parcelas")]
        public int NrParcelas { get; set; } = 1;

        [Column("parcela_atual")]
        public int ParcelaAtual { get; set; } = 1;

        [Column("observacao")]
        public string? Observacao { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("CartaoUuid")]
        public virtual CartaoCredito? CartaoCredito { get; set; }

        [ForeignKey("FaturaUuid")]
        public virtual FaturaCartao? FaturaCartao { get; set; }

        [ForeignKey("CategoriaUuid")]
        public virtual Categoria? Categoria { get; set; }

        [ForeignKey("EntidadeUuid")]
        public virtual Entidade? Entidade { get; set; }

        [NotMapped]
        public string ParcelaFormatada => $"{ParcelaAtual:D2}/{NrParcelas:D2}";

        [NotMapped]
        public bool EhParcelado => NrParcelas > 1;

        [NotMapped]
        public string DataLancamentoFormatada => DataLancamento.ToString("dd/MM/yyyy");

        [NotMapped]
        public string NomeCategoria => Categoria?.Descricao ?? "-";

        [NotMapped]
        public string NomeFavorecido => Entidade?.NomeRazao ?? "-";

        [NotMapped]
        public string ValorParcelaFormatado => ValorParcela.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorCor => "#FF5555";
    }

    // =========================================================================
    // MÓDULO DE PRODUTOS
    // =========================================================================

    [Table("categorias_produtos")]
    public class CategoriaProduto
    {
        [Key]
        [MaxLength(36)]
        [Column("categoriaprouuid")]
        public string CategoriaProUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        public override string ToString() => Descricao ?? string.Empty;
    }

    [Table("produtos")]
    public class Produto
    {
        [Key]
        [MaxLength(36)]
        [Column("produtouuid")]
        public string ProdutoUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [MaxLength(36)]
        [Column("categoriaprouuid")]
        public string? CategoriaProUuid { get; set; }

        [Column("codigo_barras")]
        public string? CodigoBarras { get; set; }

        [MaxLength(12)]
        [Column("codigo_interno")]
        public string? CodigoInterno { get; set; }

        [MaxLength(20)]
        [Column("codigo_externo")]
        public string? CodigoExterno { get; set; }

        [Required]
        [MaxLength(120)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [Column("valor_compra", TypeName = "decimal(12,2)")]
        public decimal ValorCompra { get; set; } = 0.00m;

        [Column("valor_venda", TypeName = "decimal(12,2)")]
        public decimal ValorVenda { get; set; } = 0.00m;

        [Column("valor_liquido", TypeName = "decimal(12,2)")]
        public decimal ValorLiquido { get; set; } = 0.00m;

        [Required]
        [Column("data_update")]
        public DateTime DataUpdate { get; set; } = DateTime.Today;

        [ForeignKey("CategoriaProUuid")]
        public virtual CategoriaProduto? CategoriaProduto { get; set; }

        [NotMapped]
        public string NomeCategoria => CategoriaProduto?.Descricao ?? "-";

        [NotMapped]
        public string ValorVendaFormatado => ValorVenda.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string CodigoInternoFormatado => string.IsNullOrWhiteSpace(CodigoInterno) ? "-" : CodigoInterno;

        [NotMapped]
        public string CodigoExternoFormatado => string.IsNullOrWhiteSpace(CodigoExterno) ? "-" : CodigoExterno;

        [NotMapped]
        public string CodigoBarrasFormatado => string.IsNullOrWhiteSpace(CodigoBarras) ? "-" : CodigoBarras;

        [NotMapped]
        public string ValorCompraFormatado => ValorCompra.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorLiquidoFormatado => ValorLiquido.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string DataUpdateFormatada => DataUpdate.ToString("dd/MM/yyyy");

        public override string ToString() => Descricao ?? string.Empty;
    }

    // =========================================================================
    // MÓDULO DE PEDIDOS DE VENDA
    // =========================================================================

    [Table("pedidos_venda")]
    public class PedidoVenda
    {
        [Key]
        [MaxLength(36)]
        [Column("pedidovendauuid")]
        public string PedidoVendaUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [MaxLength(50)]
        [Column("nr_pedido_externo")]
        public string? NrPedidoExterno { get; set; }

        [Required]
        [Column("data_emissao")]
        public DateTime DataEmissao { get; set; } = DateTime.Today;

        [MaxLength(36)]
        [Column("entidadeuuid")]
        public string? EntidadeUuid { get; set; }

        [MaxLength(36)]
        [Column("intermediariouuid")]
        public string? IntermediarioUuid { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("descricao")]
        public string Descricao { get; set; } = string.Empty;

        [Column("total_venda", TypeName = "decimal(12,2)")]
        public decimal TotalVenda { get; set; } = 0.00m;

        [Column("total_descontos", TypeName = "decimal(12,2)")]
        public decimal TotalDescontos { get; set; } = 0.00m;

        [Column("total_acrescimos", TypeName = "decimal(12,2)")]
        public decimal TotalAcrescimos { get; set; } = 0.00m;

        [Column("valor_liquido", TypeName = "decimal(12,2)")]
        public decimal ValorLiquido { get; set; } = 0.00m;

        [Column("prazo_pagamento_dias")]
        public int PrazoPagamentoDias { get; set; } = 0;

        // Vínculo com o Financeiro (Contas a Receber)
        [MaxLength(36)]
        [Column("categoriauuid")]
        public string? CategoriaUuid { get; set; }

        [MaxLength(36)]
        [Column("contauuid")]
        public string? ContaUuid { get; set; }

        [MaxLength(36)]
        [Column("contaspruuid")]
        public string? ContasPRUuid { get; set; }

        [Column("criado_em")]
        public DateTime? CriadoEm { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("EntidadeUuid")]
        public virtual Entidade? Entidade { get; set; }

        [ForeignKey("IntermediarioUuid")]
        public virtual Entidade? Intermediario { get; set; }

        [ForeignKey("CategoriaUuid")]
        public virtual Categoria? Categoria { get; set; }

        [ForeignKey("ContaUuid")]
        public virtual ContaCorrente? ContaCorrente { get; set; }

        [ForeignKey("ContasPRUuid")]
        public virtual ContaPR? ContaPR { get; set; }

        public virtual ICollection<PedidoVendaItem> Itens { get; set; } = new List<PedidoVendaItem>();

        [NotMapped]
        public string DataEmissaoFormatada => DataEmissao.ToString("dd/MM/yyyy");

        [NotMapped]
        public DateTime DataVencimentoPrevista => DataEmissao.Date.AddDays(Math.Max(0, PrazoPagamentoDias));

        [NotMapped]
        public string DataVencimentoFormatada => DataVencimentoPrevista.ToString("dd/MM/yyyy");

        [NotMapped]
        public string NomeEntidade => Entidade?.NomeRazao ?? "-";

        [NotMapped]
        public string NomeIntermediario => Intermediario?.NomeRazao ?? "-";

        [NotMapped]
        public string TotalVendaFormatado => TotalVenda.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string TotalDescontosFormatado => TotalDescontos.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string TotalAcrescimosFormatado => TotalAcrescimos.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorLiquidoFormatado => ValorLiquido.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string PrazoFormatado => PrazoPagamentoDias <= 0 ? "À vista" : $"{PrazoPagamentoDias} dia(s)";

        [NotMapped]
        public string StatusFinanceiroTexto => ContaPR == null ? "PENDENTE" : ContaPR.StatusTexto;

        [NotMapped]
        public string StatusFinanceiroCor => ContaPR == null ? "#FFAA00" : ContaPR.StatusCor;

        [NotMapped]
        public string NrPedidoExternoFormatado => string.IsNullOrWhiteSpace(NrPedidoExterno) ? "-" : NrPedidoExterno;

        public override string ToString() => Descricao ?? string.Empty;
    }

    [Table("pedidos_venda_itens")]
    public class PedidoVendaItem
    {
        [Key]
        [MaxLength(36)]
        [Column("pedidovendaitemuuid")]
        public string PedidoVendaItemUuid { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(36)]
        [Column("pedidovendauuid")]
        public string PedidoVendaUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("usuariouuid")]
        public string UsuarioUuid { get; set; } = string.Empty;

        [Required]
        [MaxLength(36)]
        [Column("produtouuid")]
        public string ProdutoUuid { get; set; } = string.Empty;

        [Column("quantidade", TypeName = "decimal(12,3)")]
        public decimal Quantidade { get; set; } = 1.000m;

        [Column("valor_venda", TypeName = "decimal(12,2)")]
        public decimal ValorVenda { get; set; } = 0.00m;

        [Column("descontos", TypeName = "decimal(12,2)")]
        public decimal Descontos { get; set; } = 0.00m;

        [Column("acrescimos", TypeName = "decimal(12,2)")]
        public decimal Acrescimos { get; set; } = 0.00m;

        [Column("valor_liquido", TypeName = "decimal(12,2)")]
        public decimal ValorLiquido { get; set; } = 0.00m;

        [Required]
        [Column("data_cadastro")]
        public DateTime DataCadastro { get; set; } = DateTime.Today;

        [ForeignKey("PedidoVendaUuid")]
        public virtual PedidoVenda? PedidoVenda { get; set; }

        [ForeignKey("ProdutoUuid")]
        public virtual Produto? Produto { get; set; }

        [NotMapped]
        public string NomeProduto => Produto?.Descricao ?? "-";

        [NotMapped]
        public string CodigoInternoProduto => Produto?.CodigoInternoFormatado ?? "-";

        [NotMapped]
        public string QuantidadeFormatada => Quantidade.ToString("N2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorVendaFormatado => ValorVenda.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string DescontosFormatado => Descontos.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string AcrescimosFormatado => Acrescimos.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string ValorLiquidoFormatado => ValorLiquido.ToString("C2", new CultureInfo("pt-BR"));

        [NotMapped]
        public string DataCadastroFormatada => DataCadastro.ToString("dd/MM/yyyy");
    }


    // =========================================================================
    // VIEWMODELS DE ORÇAMENTO
    // =========================================================================

    public class OrcamentoMesResumo
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        public int Ano { get; set; }
        public int Mes { get; set; }
        public bool PossuiLancamentosOrcados { get; set; }

        public decimal SaldoAnterior { get; set; }
        public decimal TotalCreditos { get; set; }
        public decimal TotalDebitos { get; set; }
        public decimal SaldoFinal => SaldoAnterior + TotalCreditos - TotalDebitos;

        public decimal SaldoAnteriorRealizado { get; set; }
        public decimal TotalCreditosRealizado { get; set; }
        public decimal TotalDebitosRealizado { get; set; }
        public decimal SaldoFinalRealizado => SaldoAnteriorRealizado + TotalCreditosRealizado - TotalDebitosRealizado;

        public string ChaveMesAno => $"{Ano:D4}-{Mes:D2}";

        public string MesAnoFormatado
        {
            get
            {
                string nomeMes = new DateTime(Ano, Mes, 1).ToString("MMMM", _cultura).ToUpperInvariant();
                return $"{Mes:D2}/{Ano:D4} - {nomeMes}";
            }
        }

        public string StatusTag => PossuiLancamentosOrcados ? "[ATIVO]" : "[PROJETADO]";
        public string CorStatus => PossuiLancamentosOrcados ? "#00FF66" : "#8899AA";

        public string SaldoAnteriorFormatado => SaldoAnterior.ToString("C2", _cultura);
        public string TotalCreditosFormatado => TotalCreditos.ToString("C2", _cultura);
        public string TotalDebitosFormatado => TotalDebitos.ToString("C2", _cultura);
        public string SaldoFinalFormatado => SaldoFinal.ToString("C2", _cultura);

        public string CorSaldoAnterior => SaldoAnterior >= 0 ? "#00FF66" : "#FF5555";
        public string CorSaldoFinal => SaldoFinal >= 0 ? "#00FF66" : "#FF5555";
    }

    public class OrcamentoCategoriaItem : INotifyPropertyChanged
    {
        private static readonly CultureInfo _cultura = new("pt-BR");

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));

        public string OrcamentoUuid { get; set; } = string.Empty;
        public string CategoriaUuid { get; set; } = string.Empty;
        public string? PaiUuid { get; set; }
        public string CategoriaDescricao { get; set; } = string.Empty;
        public string Tipo { get; set; } = "D";

        public bool EhCategoriaPai { get; set; }

        private bool _temFilhas;
        public bool TemFilhas
        {
            get => _temFilhas;
            set
            {
                if (_temFilhas != value)
                {
                    _temFilhas = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BotaoExpansaoTexto));
                    OnPropertyChanged(nameof(MostrarSubtotalPai));
                    OnPropertyChanged(nameof(MostrarEntradaEditavel));
                }
            }
        }

        private bool _estaExpandida = true;
        public bool EstaExpandida
        {
            get => _estaExpandida;
            set
            {
                if (_estaExpandida != value)
                {
                    _estaExpandida = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BotaoExpansaoTexto));
                }
            }
        }

        private decimal _valorPlanejado;
        public decimal ValorPlanejado
        {
            get => _valorPlanejado;
            set
            {
                if (_valorPlanejado != value)
                {
                    _valorPlanejado = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(PercentualAtingido));
                    OnPropertyChanged(nameof(PercentualFormatado));
                    OnPropertyChanged(nameof(CorDesvio));
                }
            }
        }

        private string _valorPlanejadoTexto = "0,00";
        public string ValorPlanejadoTexto
        {
            get => _valorPlanejadoTexto;
            set
            {
                if (_valorPlanejadoTexto != value)
                {
                    _valorPlanejadoTexto = value;
                    OnPropertyChanged();
                }
            }
        }

        private decimal _valorRealizado;
        public decimal ValorRealizado
        {
            get => _valorRealizado;
            set
            {
                if (_valorRealizado != value)
                {
                    _valorRealizado = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(PercentualAtingido));
                    OnPropertyChanged(nameof(PercentualFormatado));
                    OnPropertyChanged(nameof(CorDesvio));
                }
            }
        }

        private string _valorRealizadoTexto = "0,00";
        public string ValorRealizadoTexto
        {
            get => _valorRealizadoTexto;
            set
            {
                if (_valorRealizadoTexto != value)
                {
                    _valorRealizadoTexto = value;
                    OnPropertyChanged();
                }
            }
        }

        private decimal _subtotalPlanejadoPai;
        public decimal SubtotalPlanejadoPai
        {
            get => _subtotalPlanejadoPai;
            set
            {
                if (_subtotalPlanejadoPai != value)
                {
                    _subtotalPlanejadoPai = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(SubtotalPlanejadoPaiTexto));
                    OnPropertyChanged(nameof(PercentualAtingido));
                    OnPropertyChanged(nameof(PercentualFormatado));
                    OnPropertyChanged(nameof(CorDesvio));
                }
            }
        }

        private decimal _subtotalRealizadoPai;
        public decimal SubtotalRealizadoPai
        {
            get => _subtotalRealizadoPai;
            set
            {
                if (_subtotalRealizadoPai != value)
                {
                    _subtotalRealizadoPai = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(SubtotalRealizadoPaiTexto));
                    OnPropertyChanged(nameof(PercentualAtingido));
                    OnPropertyChanged(nameof(PercentualFormatado));
                    OnPropertyChanged(nameof(CorDesvio));
                }
            }
        }

        public string SubtotalPlanejadoPaiTexto => _subtotalPlanejadoPai.ToString("C2", _cultura);
        public string SubtotalRealizadoPaiTexto => _subtotalRealizadoPai.ToString("C2", _cultura);

        public bool MostrarBotaoPai => EhCategoriaPai;
        public bool MostrarLinhaFilha => !EhCategoriaPai;

        public bool MostrarSubtotalPai => EhCategoriaPai && TemFilhas;
        public bool MostrarEntradaEditavel => !(EhCategoriaPai && TemFilhas);

        public string BotaoExpansaoTexto => TemFilhas ? (EstaExpandida ? "[-]" : "[+]") : "•";

        public string TituloPai => CategoriaDescricao.ToUpperInvariant();
        public string TituloFilha => $"└─ {CategoriaDescricao}";

        public string CorValor => Tipo == "C" ? "#3399FF" : "#FF5555";

        public decimal PercentualAtingido
        {
            get
            {
                decimal plan = MostrarSubtotalPai ? SubtotalPlanejadoPai : ValorPlanejado;
                decimal real = MostrarSubtotalPai ? SubtotalRealizadoPai : ValorRealizado;
                return plan > 0 ? (real / plan) * 100m : (real > 0 ? 100m : 0m);
            }
        }

        public string PercentualFormatado
        {
            get
            {
                decimal plan = MostrarSubtotalPai ? SubtotalPlanejadoPai : ValorPlanejado;
                decimal real = MostrarSubtotalPai ? SubtotalRealizadoPai : ValorRealizado;
                return plan > 0 ? $"{PercentualAtingido:N1}%" : (real > 0 ? "100%*" : "-");
            }
        }

        public string CorDesvio
        {
            get
            {
                decimal plan = MostrarSubtotalPai ? SubtotalPlanejadoPai : ValorPlanejado;
                decimal real = MostrarSubtotalPai ? SubtotalRealizadoPai : ValorRealizado;

                if (Tipo == "C")
                    return real >= plan ? "#00FF66" : "#FFAA00";
                else
                    return real > plan ? "#FF5555" : "#00FF66";
            }
        }
    }
}