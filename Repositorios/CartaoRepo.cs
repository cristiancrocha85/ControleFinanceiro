using System.Data.SQLite;
using System.Globalization;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    /// <summary>
    /// Cartões de crédito.
    /// Regras:
    ///  • A fatura é identificada pelo mês do fechamento ("yyyy-MM").
    ///  • Compra feita ANTES do dia de fechamento cai na fatura daquele mês; no dia do fechamento ou depois, na do mês seguinte.
    ///  • A fatura vence no mesmo mês do fechamento se o dia de vencimento for maior que o de fechamento; senão, no mês seguinte.
    ///  • Cada parcela entra nos gastos (categorias, orçamento, gráficos) no mês da sua fatura.
    ///  • Pagar a fatura só tira o dinheiro da conta — não conta como despesa de novo.
    /// </summary>
    public static class CartaoRepo
    {
        // ================================================================ datas

        public static string Mes(DateTime d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        public static DateTime InicioDoMes(string mes) =>
            DateTime.ParseExact(mes + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static DateTime Dia(int ano, int mes, int dia) =>
            new DateTime(ano, mes, Math.Min(dia, DateTime.DaysInMonth(ano, mes)));

        /// <summary>Em qual fatura cai uma compra feita nesta data.</summary>
        public static string FaturaDaCompra(Cartao c, DateTime data)
        {
            DateTime fechamento = Dia(data.Year, data.Month, c.DiaFechamento);
            return data.Date < fechamento ? Mes(data) : Mes(data.AddMonths(1));
        }

        public static DateTime Fechamento(Cartao c, string mes)
        {
            DateTime ini = InicioDoMes(mes);
            return Dia(ini.Year, ini.Month, c.DiaFechamento);
        }

        public static DateTime Vencimento(Cartao c, string mes)
        {
            DateTime ini = InicioDoMes(mes);
            DateTime baseMes = c.DiaVencimento > c.DiaFechamento ? ini : ini.AddMonths(1);
            return Dia(baseMes.Year, baseMes.Month, c.DiaVencimento);
        }

        /// <summary>Fatura que está recebendo compras hoje.</summary>
        public static string FaturaAtual(Cartao c) => FaturaDaCompra(c, DateTime.Today);

        // ================================================================ cartões

        private static Cartao MapearCartao(SQLiteDataReader r) => new Cartao
        {
            Id = r.Int("id"),
            Nome = r.Str("nome"),
            Cor = r.Str("cor"),
            Limite = r.Reais("limite"),
            DiaFechamento = r.Int("dia_fechamento"),
            DiaVencimento = r.Int("dia_vencimento"),
            ContaPagamentoId = r.IntN("conta_pagamento_id"),
            Ativo = r.Bool("ativo")
        };

        public static List<Cartao> Listar(bool incluirArquivados = false) =>
            Db.Consultar("SELECT * FROM cartoes " + (incluirArquivados ? "" : "WHERE ativo = 1 ") + "ORDER BY ativo DESC, nome;", MapearCartao);

        public static void Salvar(Cartao c)
        {
            if (string.IsNullOrWhiteSpace(c.Nome)) throw new InvalidOperationException("Informe o nome do cartão.");
            if (c.DiaFechamento < 1 || c.DiaFechamento > 31 || c.DiaVencimento < 1 || c.DiaVencimento > 31)
                throw new InvalidOperationException("Os dias de fechamento e vencimento precisam estar entre 1 e 31.");

            var p = new (string, object)[]
            {
                ("@n", c.Nome.Trim()), ("@cor", c.Cor), ("@lim", Dinheiro.ParaCentavos(c.Limite)),
                ("@f", c.DiaFechamento), ("@v", c.DiaVencimento), ("@conta", Db.IdOuNulo(c.ContaPagamentoId)),
                ("@a", c.Ativo ? 1 : 0), ("@id", c.Id)
            };
            if (c.Id == 0)
                c.Id = (int)Db.Inserir(@"INSERT INTO cartoes (nome, cor, limite, dia_fechamento, dia_vencimento, conta_pagamento_id, ativo)
VALUES (@n, @cor, @lim, @f, @v, @conta, @a);", p);
            else
                Db.Executar(@"UPDATE cartoes SET nome=@n, cor=@cor, limite=@lim, dia_fechamento=@f, dia_vencimento=@v,
       conta_pagamento_id=@conta, ativo=@a WHERE id=@id;", p);
        }

        public static bool TemCompras(int cartaoId) =>
            Db.EscalarLong("SELECT COUNT(*) FROM cartao_compras WHERE cartao_id=@id;", ("@id", cartaoId)) > 0;

        public static void Excluir(int cartaoId) => Db.Executar("DELETE FROM cartoes WHERE id=@id;", ("@id", cartaoId));

        // ================================================================ compras

        public static CartaoCompra ObterCompra(int id) =>
            Db.Consultar("SELECT * FROM cartao_compras WHERE id=@id;", r => new CartaoCompra
            {
                Id = r.Int("id"),
                CartaoId = r.Int("cartao_id"),
                Data = r.Data("data"),
                Descricao = r.Str("descricao"),
                CategoriaId = r.IntN("categoria_id"),
                SubcategoriaId = r.IntN("subcategoria_id"),
                ValorTotal = r.Reais("valor_total"),
                Parcelas = r.Int("parcelas"),
                Obs = r.Str("obs")
            }, ("@id", id)).FirstOrDefault() is CartaoCompra c
                ? ComValores(c)
                : null;

        private static CartaoCompra ComValores(CartaoCompra c)
        {
            c.Valores = Db.Consultar("SELECT valor FROM cartao_parcelas WHERE compra_id=@id ORDER BY numero;", r => r.Reais("valor"), ("@id", c.Id));
            return c;
        }

        /// <summary>Divisão automática em centavos: partes iguais, o que sobra vai para a 1ª parcela.</summary>
        public static List<long> DividirAutomatico(long total, int parcelas)
        {
            long parcela = total / parcelas;
            long resto = total - parcela * parcelas;
            return Enumerable.Range(0, parcelas).Select(i => parcela + (i == 0 ? resto : 0)).ToList();
        }

        /// <summary>Grava a compra e (re)gera as parcelas, cada uma na sua fatura.</summary>
        public static void SalvarCompra(Cartao cartao, CartaoCompra c)
        {
            if (string.IsNullOrWhiteSpace(c.Descricao)) throw new InvalidOperationException("Informe a descrição da compra.");
            if (c.Parcelas < 1 || c.Parcelas > 48) throw new InvalidOperationException("Informe de 1 a 48 parcelas.");
            bool ajustado = c.Parcelas > 1 && c.ValorPrimeira.HasValue && c.ValorDemais.HasValue;
            if (ajustado && (c.ValorPrimeira <= 0 || c.ValorDemais <= 0))
                throw new InvalidOperationException("O valor das parcelas precisa ser maior que zero.");
            if (!ajustado && c.ValorTotal <= 0) throw new InvalidOperationException("O valor precisa ser maior que zero.");
            if (!c.CategoriaId.HasValue) throw new InvalidOperationException("Escolha a categoria.");

            // Não deixa mexer em parcela que já está numa fatura paga
            if (c.Id > 0 && CompraTemParcelaPaga(c.Id))
                throw new InvalidOperationException("Esta compra tem parcelas em faturas já pagas e não pode ser alterada. Desfaça o pagamento da fatura antes.");

            List<long> valores = ajustado
                ? Enumerable.Range(0, c.Parcelas).Select(i => Dinheiro.ParaCentavos(i == 0 ? c.ValorPrimeira.Value : c.ValorDemais.Value)).ToList()
                : DividirAutomatico(Dinheiro.ParaCentavos(c.ValorTotal), c.Parcelas);
            long total = valores.Sum();
            string primeira = FaturaDaCompra(cartao, c.Data);

            Db.EmTransacao((con, tr) =>
            {
                var p = new (string, object)[]
                {
                    ("@cartao", cartao.Id), ("@d", Db.Data(c.Data)), ("@desc", c.Descricao.Trim()),
                    ("@cat", Db.IdOuNulo(c.CategoriaId)), ("@sub", Db.IdOuNulo(c.SubcategoriaId)),
                    ("@v", total), ("@n", c.Parcelas), ("@o", c.Obs), ("@id", c.Id)
                };
                if (c.Id == 0)
                {
                    c.Id = (int)Db.InserirNa(con, tr, @"INSERT INTO cartao_compras (cartao_id, data, descricao, categoria_id, subcategoria_id, valor_total, parcelas, obs)
VALUES (@cartao, @d, @desc, @cat, @sub, @v, @n, @o);", p);
                }
                else
                {
                    Db.ExecutarNa(con, tr, @"UPDATE cartao_compras SET cartao_id=@cartao, data=@d, descricao=@desc, categoria_id=@cat,
       subcategoria_id=@sub, valor_total=@v, parcelas=@n, obs=@o WHERE id=@id;", p);
                    Db.ExecutarNa(con, tr, "DELETE FROM cartao_parcelas WHERE compra_id=@id;", ("@id", c.Id));
                }

                DateTime inicio = InicioDoMes(primeira);
                for (int i = 0; i < c.Parcelas; i++)
                {
                    long valor = valores[i];
                    Db.InserirNa(con, tr, "INSERT INTO cartao_parcelas (compra_id, numero, valor, fatura) VALUES (@c, @n, @v, @f);",
                        ("@c", c.Id), ("@n", i + 1), ("@v", valor), ("@f", Mes(inicio.AddMonths(i))));
                }
            });
        }

        public static bool CompraTemParcelaPaga(int compraId) =>
            Db.EscalarLong(@"
SELECT COUNT(*) FROM cartao_parcelas p
JOIN cartao_compras c ON c.id = p.compra_id
JOIN cartao_faturas f ON f.cartao_id = c.cartao_id AND f.mes = p.fatura AND f.pago_em IS NOT NULL
WHERE p.compra_id = @id;", ("@id", compraId)) > 0;

        public static void ExcluirCompra(int compraId)
        {
            if (CompraTemParcelaPaga(compraId))
                throw new InvalidOperationException("Esta compra tem parcelas em faturas já pagas e não pode ser excluída. Desfaça o pagamento da fatura antes.");
            Db.Executar("DELETE FROM cartao_compras WHERE id=@id;", ("@id", compraId));
        }

        // ================================================================ faturas

        public static List<CartaoParcela> ParcelasDaFatura(int cartaoId, string mes) =>
            Db.Consultar(@"
SELECT p.*, c.data AS data_compra, c.descricao, c.parcelas, cat.nome AS categoria_nome, s.nome AS subcategoria_nome
FROM cartao_parcelas p
JOIN cartao_compras c ON c.id = p.compra_id
LEFT JOIN categorias cat ON cat.id = c.categoria_id
LEFT JOIN subcategorias s ON s.id = c.subcategoria_id
WHERE c.cartao_id = @cartao AND p.fatura = @mes
ORDER BY c.data DESC, c.id DESC;", r => new CartaoParcela
            {
                Id = r.Int("id"),
                CompraId = r.Int("compra_id"),
                Numero = r.Int("numero"),
                Valor = r.Reais("valor"),
                Fatura = r.Str("fatura"),
                DataCompra = r.Data("data_compra"),
                Descricao = r.Str("descricao"),
                Parcelas = r.Int("parcelas"),
                CategoriaNome = r.Str("categoria_nome"),
                SubcategoriaNome = r.Str("subcategoria_nome")
            }, ("@cartao", cartaoId), ("@mes", mes));

        /// <summary>Total de cada fatura do cartão (mês → valor), incluindo as futuras com parcelas.</summary>
        public static Dictionary<string, decimal> TotaisPorFatura(int cartaoId)
        {
            var dic = new Dictionary<string, decimal>();
            foreach (var (mes, v) in Db.Consultar(@"
SELECT p.fatura, SUM(p.valor) AS v FROM cartao_parcelas p
JOIN cartao_compras c ON c.id = p.compra_id
WHERE c.cartao_id = @c GROUP BY p.fatura;", r => (r.Str("fatura"), r.Reais("v")), ("@c", cartaoId)))
                dic[mes] = v;
            return dic;
        }

        public class Pagamento
        {
            public string Mes { get; set; }
            public DateTime? PagoEm { get; set; }
            public decimal? ValorPago { get; set; }
            public int? ContaId { get; set; }
            public string ContaNome { get; set; }
            public string FormaPagamento { get; set; }
        }

        public static Dictionary<string, Pagamento> Pagamentos(int cartaoId)
        {
            var dic = new Dictionary<string, Pagamento>();
            foreach (var p in Db.Consultar(@"
SELECT f.*, cb.nome AS conta_nome FROM cartao_faturas f
LEFT JOIN contas_bancarias cb ON cb.id = f.conta_id
WHERE f.cartao_id = @c;", r => new Pagamento
                     {
                         Mes = r.Str("mes"),
                         PagoEm = r.DataN("pago_em"),
                         ValorPago = r.ReaisN("valor_pago"),
                         ContaId = r.IntN("conta_id"),
                         ContaNome = r.Str("conta_nome"),
                         FormaPagamento = r.Str("forma_pagamento")
                     }, ("@c", cartaoId)))
                dic[p.Mes] = p;
            return dic;
        }

        /// <summary>Limite usado = todas as parcelas de faturas que ainda não foram pagas.</summary>
        public static decimal LimiteUsado(int cartaoId) =>
            Dinheiro.DeCentavos(Db.EscalarLong(@"
SELECT COALESCE(SUM(p.valor), 0) FROM cartao_parcelas p
JOIN cartao_compras c ON c.id = p.compra_id
LEFT JOIN cartao_faturas f ON f.cartao_id = c.cartao_id AND f.mes = p.fatura
WHERE c.cartao_id = @c AND f.pago_em IS NULL;", ("@c", cartaoId)));

        public static void PagarFatura(int cartaoId, string mes, DateTime data, decimal valor, int? contaId, string forma)
        {
            if (valor <= 0) throw new InvalidOperationException("O valor pago precisa ser maior que zero.");
            Db.Executar(@"INSERT OR REPLACE INTO cartao_faturas (cartao_id, mes, pago_em, valor_pago, conta_id, forma_pagamento)
VALUES (@c, @m, @d, @v, @conta, @f);",
                ("@c", cartaoId), ("@m", mes), ("@d", Db.Data(data)), ("@v", Dinheiro.ParaCentavos(valor)),
                ("@conta", Db.IdOuNulo(contaId)), ("@f", forma));
        }

        public static void DesfazerPagamento(int cartaoId, string mes) =>
            Db.Executar("DELETE FROM cartao_faturas WHERE cartao_id=@c AND mes=@m;", ("@c", cartaoId), ("@m", mes));

        /// <summary>Faturas fechadas e não pagas que vencem até a data (para avisos e projeção).</summary>
        public static List<(Cartao Cartao, string Mes, DateTime Vencimento, decimal Total)> FaturasAPagarAte(DateTime ate)
        {
            var lista = new List<(Cartao, string, DateTime, decimal)>();
            foreach (var c in Listar())
            {
                var pagos = Pagamentos(c.Id);
                foreach (var kv in TotaisPorFatura(c.Id))
                {
                    if (kv.Value <= 0 || (pagos.TryGetValue(kv.Key, out var p) && p.PagoEm.HasValue)) continue;
                    DateTime venc = Vencimento(c, kv.Key);
                    if (venc <= ate) lista.Add((c, kv.Key, venc, kv.Value));
                }
            }
            return lista.OrderBy(x => x.Item3).ToList();
        }
    }
}
