namespace ControleFinanceiro.Modelos
{
    public static class TipoLancamento
    {
        public const string Receita = "R";
        public const string Despesa = "D";
        public const string Transferencia = "T";
    }

    /// <summary>Formas de pagamento oferecidas nas listas. Pix vem primeiro por ser o mais usado.</summary>
    public static class FormaPagamento
    {
        public static readonly string[] Opcoes = { "Pix", "Débito", "Crédito", "Boleto", "Dinheiro", "TED/DOC" };
        public const string Padrao = "Pix";
    }

    public class ContaBancaria
    {
        public int Id { get; set; }
        public string Nome { get; set; }
        public string Tipo { get; set; } = "Conta corrente";
        public decimal SaldoInicial { get; set; }
        public bool Ativa { get; set; } = true;

        public string Sigla
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Nome)) return "?";
                if (Tipo == "Dinheiro") return "$";
                string[] partes = Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return partes.Length > 1
                    ? (partes[0].Substring(0, 1) + partes[1].Substring(0, 1)).ToUpperInvariant()
                    : Nome.Substring(0, Math.Min(2, Nome.Length)).ToUpperInvariant();
            }
        }

        public override string ToString() => Nome;
    }

    public class Categoria
    {
        public int Id { get; set; }
        public string Nome { get; set; }
        public string Tipo { get; set; } = TipoLancamento.Despesa;
        public string Cor { get; set; } = "#6E9BFF";
        public decimal? LimiteMensal { get; set; }
        public List<Subcategoria> Subcategorias { get; set; } = new List<Subcategoria>();

        public override string ToString() => Nome;
    }

    public class Subcategoria
    {
        public int Id { get; set; }
        public int CategoriaId { get; set; }
        public string Nome { get; set; }

        public override string ToString() => Nome;
    }

    public class Lancamento
    {
        public int Id { get; set; }
        public DateTime Data { get; set; } = DateTime.Today;
        public string Tipo { get; set; } = TipoLancamento.Despesa;
        public string Descricao { get; set; }
        public int? CategoriaId { get; set; }
        public int? SubcategoriaId { get; set; }
        public int ContaId { get; set; }
        public int? ContaDestinoId { get; set; }
        public decimal Valor { get; set; }
        public bool Efetivado { get; set; } = true;
        public string Obs { get; set; }
        public string Grupo { get; set; }
        public int? ContaPagarId { get; set; }
        public string FormaPagamento { get; set; }
        public string IdExterno { get; set; }

        // Preenchidos na consulta (nomes para exibir)
        public string CategoriaNome { get; set; }
        public string SubcategoriaNome { get; set; }
        public string ContaNome { get; set; }
        public string ContaDestinoNome { get; set; }
    }

    public class ContaPagar
    {
        public int Id { get; set; }
        public string Descricao { get; set; }
        public int? CategoriaId { get; set; }
        public int? SubcategoriaId { get; set; }
        public int? ContaId { get; set; }
        public DateTime Vencimento { get; set; } = DateTime.Today;
        public decimal Valor { get; set; }
        public bool Fixa { get; set; }
        public string Grupo { get; set; }
        public DateTime? PagoEm { get; set; }
        public decimal? Encargos { get; set; }
        public decimal? ValorPago { get; set; }
        public int? LancamentoId { get; set; }
        public string Obs { get; set; }
        public string FormaPagamento { get; set; }

        public string CategoriaNome { get; set; }
        public string SubcategoriaNome { get; set; }
        public string ContaNome { get; set; }

        public bool Paga => PagoEm.HasValue;
    }

    public class CriptoAtivo
    {
        public int Id { get; set; }
        public string Simbolo { get; set; }
        public string Nome { get; set; }
        public string CoingeckoId { get; set; }
        public decimal? Cotacao { get; set; }
        public DateTime? CotacaoEm { get; set; }

        public override string ToString() => $"{Nome} ({Simbolo})";
    }

    public class CriptoTransacao
    {
        public int Id { get; set; }
        public int AtivoId { get; set; }
        public DateTime Data { get; set; } = DateTime.Today;
        public string Tipo { get; set; } = "C"; // C = compra, V = venda
        public decimal Quantidade { get; set; }
        public decimal PrecoUnitario { get; set; }
        public decimal Taxa { get; set; }
        public string Obs { get; set; }

        public string AtivoSimbolo { get; set; }
        public string AtivoNome { get; set; }
    }

    public class CambioSimulacao
    {
        public int Id { get; set; }
        public DateTime Data { get; set; } = DateTime.Today;
        public string Moeda { get; set; }
        public string Operacao { get; set; }
        public decimal Cotacao { get; set; }
        public decimal Iof { get; set; }
        public decimal ValorMoeda { get; set; }
        public decimal Taxas { get; set; }
        public decimal Total { get; set; }
    }

    /// <summary>Aplicação de renda fixa (Tesouro, CDB, LCI/LCA, caixinha...).</summary>
    public class Investimento
    {
        public int Id { get; set; }
        public string Nome { get; set; }
        public string Tipo { get; set; } = "CDB";
        public string Instituicao { get; set; }
        public DateTime DataAplicacao { get; set; } = DateTime.Today;
        public string Taxa { get; set; }
        public DateTime? Vencimento { get; set; }
        public bool LiquidezDiaria { get; set; }
        public decimal ValorAtual { get; set; }
        public DateTime? AtualizadoEm { get; set; }
        public bool Ativo { get; set; } = true;
        public string Obs { get; set; }

        /// <summary>manual, cdi, selic, ipca, pre ou poupanca. Diferente de manual = o programa calcula o rendimento sozinho.</summary>
        public string Indexador { get; set; } = "manual";
        /// <summary>100 = 100% do CDI/Selic; 6,5 = IPCA + 6,5% a.a.; 12,5 = 12,5% a.a. (prefixado).</summary>
        public decimal? IndiceTaxa { get; set; }
        public bool Automatico => !string.IsNullOrEmpty(Indexador) && Indexador != "manual";

        // Calculados na consulta
        public decimal TotalAplicado { get; set; }
        public decimal TotalResgatado { get; set; }

        /// <summary>Dinheiro seu que ainda está aplicado (aplicado − resgatado).</summary>
        public decimal Investido => TotalAplicado - TotalResgatado;
        public decimal Rendimento => ValorAtual - Investido;
    }

    /// <summary>Compra (C) ou venda (V) de ação ou FII.</summary>
    public class AcaoTransacao
    {
        public int Id { get; set; }
        public string Ticker { get; set; }
        public DateTime Data { get; set; } = DateTime.Today;
        public string Tipo { get; set; } = "C";
        public decimal Quantidade { get; set; }
        public decimal Preco { get; set; }
        public decimal Taxa { get; set; }
        public decimal Total { get; set; }
        public int? ContaId { get; set; }
        public string Obs { get; set; }
    }

    /// <summary>Dividendo / rendimento recebido.</summary>
    public class AcaoProvento
    {
        public int Id { get; set; }
        public string Ticker { get; set; }
        public DateTime Data { get; set; } = DateTime.Today;
        public decimal Valor { get; set; }
        public int? ContaId { get; set; }
        public int? LancamentoId { get; set; }
        public string Obs { get; set; }
    }

    public class Cartao
    {
        public int Id { get; set; }
        public string Nome { get; set; }
        public string Cor { get; set; } = "#8A05BE";
        public decimal Limite { get; set; }
        public int DiaFechamento { get; set; } = 1;
        public int DiaVencimento { get; set; } = 10;
        public int? ContaPagamentoId { get; set; }
        public bool Ativo { get; set; } = true;

        public override string ToString() => Nome;
    }

    public class CartaoCompra
    {
        public int Id { get; set; }
        public int CartaoId { get; set; }
        public DateTime Data { get; set; } = DateTime.Today;
        public string Descricao { get; set; }
        public int? CategoriaId { get; set; }
        public int? SubcategoriaId { get; set; }
        public decimal ValorTotal { get; set; }
        public int Parcelas { get; set; } = 1;
        public string Obs { get; set; }

        /// <summary>
        /// Valores ajustados à mão (juros, 1ª parcela com centavos a mais...). Se preenchidos, o total passa a ser
        /// 1ª + demais × (parcelas − 1). Nulos = divide o ValorTotal igualmente.
        /// </summary>
        public decimal? ValorPrimeira { get; set; }
        public decimal? ValorDemais { get; set; }

        /// <summary>Valores das parcelas gravadas (preenchido em ObterCompra).</summary>
        public List<decimal> Valores { get; set; } = new List<decimal>();
    }

    /// <summary>Uma parcela já com os dados da compra, para mostrar na fatura.</summary>
    public class CartaoParcela
    {
        public int Id { get; set; }
        public int CompraId { get; set; }
        public int Numero { get; set; }
        public decimal Valor { get; set; }
        public string Fatura { get; set; }

        public DateTime DataCompra { get; set; }
        public string Descricao { get; set; }
        public int Parcelas { get; set; }
        public string CategoriaNome { get; set; }
        public string SubcategoriaNome { get; set; }
    }

    public class Meta
    {
        public int Id { get; set; }
        public string Nome { get; set; }
        public decimal Alvo { get; set; }
        /// <summary>Mês limite (sempre dia 1). Nulo = sem prazo.</summary>
        public DateTime? Prazo { get; set; }
        public string Cor { get; set; } = "#3DCB8E";
        public int? InvestimentoId { get; set; }
        public DateTime CriadaEm { get; set; } = DateTime.Today;

        // Preenchidos na consulta
        public string InvestimentoNome { get; set; }
        /// <summary>Quanto já está guardado (saldo do investimento ligado, ou a soma do que foi guardado à mão).</summary>
        public decimal Guardado { get; set; }
        /// <summary>Quanto entrou na meta no mês atual.</summary>
        public decimal GuardadoNoMes { get; set; }

        public decimal Falta => Math.Max(0m, Alvo - Guardado);
        public bool Concluida => Alvo > 0 && Guardado >= Alvo;

        /// <summary>Meses até o prazo, contando o mês atual. 0 = o prazo já passou. Nulo = sem prazo.</summary>
        public int? MesesRestantes(DateTime hoje) =>
            Prazo.HasValue ? Math.Max(0, (Prazo.Value.Year - hoje.Year) * 12 + Prazo.Value.Month - hoje.Month + 1) : (int?)null;

        /// <summary>Quanto precisa guardar por mês para chegar no prazo.</summary>
        public decimal MensalNecessario(DateTime hoje)
        {
            int? m = MesesRestantes(hoje);
            if (Concluida || m == null || m.Value == 0) return 0m;
            return Math.Round(Falta / m.Value, 2);
        }
    }
}
