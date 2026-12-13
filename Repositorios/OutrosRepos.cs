using System.Data.SQLite;
using System.Globalization;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    public static class PlanejamentoRepo
    {
        /// <summary>Receita prevista de cada mês do ano (mês → valor). Meses sem previsão não aparecem.</summary>
        public static Dictionary<int, decimal> ReceitaPrevista(int ano)
        {
            var dic = new Dictionary<int, decimal>();
            foreach (var (mes, valor) in Db.Consultar("SELECT mes, valor FROM receita_prevista WHERE ano=@a;",
                         r => (r.Int("mes"), r.Reais("valor")), ("@a", ano)))
                dic[mes] = valor;
            return dic;
        }

        public static decimal? ReceitaPrevista(int ano, int mes)
        {
            object v = Db.Escalar("SELECT valor FROM receita_prevista WHERE ano=@a AND mes=@m;", ("@a", ano), ("@m", mes));
            return v == null ? null : Dinheiro.DeCentavos(Convert.ToInt64(v, CultureInfo.InvariantCulture));
        }

        public static void GravarReceitaPrevista(int ano, int mes, decimal? valor)
        {
            if (valor.HasValue)
                Db.Executar("INSERT OR REPLACE INTO receita_prevista (ano, mes, valor) VALUES (@a, @m, @v);",
                    ("@a", ano), ("@m", mes), ("@v", Dinheiro.ParaCentavos(valor.Value)));
            else
                Db.Executar("DELETE FROM receita_prevista WHERE ano=@a AND mes=@m;", ("@a", ano), ("@m", mes));
        }

        /// <summary>Copia o valor de um mês para os meses seguintes do mesmo ano.</summary>
        public static void RepetirAteDezembro(int ano, int mesInicial, decimal valor)
        {
            Db.EmTransacao((con, tr) =>
            {
                for (int m = mesInicial; m <= 12; m++)
                    Db.ExecutarNa(con, tr, "INSERT OR REPLACE INTO receita_prevista (ano, mes, valor) VALUES (@a, @m, @v);",
                        ("@a", ano), ("@m", m), ("@v", Dinheiro.ParaCentavos(valor)));
            });
        }
    }

    public static class CriptoRepo
    {
        public static List<CriptoAtivo> Ativos() =>
            Db.Consultar("SELECT * FROM cripto_ativos ORDER BY id;", r => new CriptoAtivo
            {
                Id = r.Int("id"),
                Simbolo = r.Str("simbolo"),
                Nome = r.Str("nome"),
                CoingeckoId = r.Str("coingecko_id"),
                Cotacao = r.Nulo("cotacao") ? null : r.Dec("cotacao"),
                CotacaoEm = r.Nulo("cotacao_em")
                    ? null
                    : DateTime.ParseExact(r.Str("cotacao_em"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            });

        public static void AdicionarAtivo(CriptoAtivo a)
        {
            if (string.IsNullOrWhiteSpace(a.Simbolo) || string.IsNullOrWhiteSpace(a.CoingeckoId))
                throw new InvalidOperationException("Informe o símbolo e o identificador da moeda no CoinGecko.");
            long existe = Db.EscalarLong("SELECT COUNT(*) FROM cripto_ativos WHERE coingecko_id=@i;", ("@i", a.CoingeckoId.Trim().ToLowerInvariant()));
            if (existe > 0) throw new InvalidOperationException("Essa moeda já está cadastrada.");
            a.Id = (int)Db.Inserir("INSERT INTO cripto_ativos (simbolo, nome, coingecko_id) VALUES (@s, @n, @i);",
                ("@s", a.Simbolo.Trim().ToUpperInvariant()),
                ("@n", string.IsNullOrWhiteSpace(a.Nome) ? a.Simbolo.Trim().ToUpperInvariant() : a.Nome.Trim()),
                ("@i", a.CoingeckoId.Trim().ToLowerInvariant()));
        }

        public static void GravarCotacao(int ativoId, decimal cotacao, DateTime quando) =>
            Db.Executar("UPDATE cripto_ativos SET cotacao=@c, cotacao_em=@q WHERE id=@id;",
                ("@c", Db.Dec(cotacao)), ("@q", quando.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)), ("@id", ativoId));

        public static List<CriptoTransacao> Transacoes() =>
            Db.Consultar(@"
SELECT t.*, a.simbolo, a.nome FROM cripto_transacoes t
JOIN cripto_ativos a ON a.id = t.ativo_id
ORDER BY t.data DESC, t.id DESC;", r => new CriptoTransacao
            {
                Id = r.Int("id"),
                AtivoId = r.Int("ativo_id"),
                Data = r.Data("data"),
                Tipo = r.Str("tipo"),
                Quantidade = r.Dec("quantidade"),
                PrecoUnitario = r.Dec("preco_unitario"),
                Taxa = r.Reais("taxa"),
                Obs = r.Str("obs"),
                AtivoSimbolo = r.Str("simbolo"),
                AtivoNome = r.Str("nome")
            });

        public static void SalvarTransacao(CriptoTransacao t)
        {
            if (t.AtivoId <= 0) throw new InvalidOperationException("Escolha a moeda.");
            if (t.Quantidade <= 0) throw new InvalidOperationException("A quantidade precisa ser maior que zero.");
            if (t.PrecoUnitario <= 0) throw new InvalidOperationException("O preço precisa ser maior que zero.");
            if (t.Tipo != "C" && t.Tipo != "V") throw new InvalidOperationException("Operação inválida.");

            var p = new (string, object)[]
            {
                ("@a", t.AtivoId), ("@d", Db.Data(t.Data)), ("@t", t.Tipo), ("@q", Db.Dec(t.Quantidade)),
                ("@p", Db.Dec(t.PrecoUnitario)), ("@tx", Dinheiro.ParaCentavos(t.Taxa)), ("@o", t.Obs), ("@id", t.Id)
            };
            if (t.Id == 0)
                t.Id = (int)Db.Inserir(@"INSERT INTO cripto_transacoes (ativo_id, data, tipo, quantidade, preco_unitario, taxa, obs)
VALUES (@a, @d, @t, @q, @p, @tx, @o);", p);
            else
                Db.Executar(@"UPDATE cripto_transacoes SET ativo_id=@a, data=@d, tipo=@t, quantidade=@q, preco_unitario=@p, taxa=@tx, obs=@o
WHERE id=@id;", p);
        }

        public static void ExcluirTransacao(int id) => Db.Executar("DELETE FROM cripto_transacoes WHERE id=@id;", ("@id", id));
    }

    public static class CambioRepo
    {
        public static List<CambioSimulacao> Ultimas(int quantidade = 15) =>
            Db.Consultar("SELECT * FROM cambio_simulacoes ORDER BY id DESC LIMIT @q;", r => new CambioSimulacao
            {
                Id = r.Int("id"),
                Data = r.Data("data"),
                Moeda = r.Str("moeda"),
                Operacao = r.Str("operacao"),
                Cotacao = r.Dec("cotacao"),
                Iof = r.Dec("iof"),
                ValorMoeda = r.Dec("valor_moeda"),
                Taxas = r.Reais("taxas"),
                Total = r.Reais("total")
            }, ("@q", quantidade));

        public static void Salvar(CambioSimulacao s) =>
            Db.Inserir(@"INSERT INTO cambio_simulacoes (data, moeda, operacao, cotacao, iof, valor_moeda, taxas, total)
VALUES (@d, @m, @o, @c, @i, @v, @t, @tot);",
                ("@d", Db.Data(s.Data)), ("@m", s.Moeda), ("@o", s.Operacao), ("@c", Db.Dec(s.Cotacao)),
                ("@i", Db.Dec(s.Iof)), ("@v", Db.Dec(s.ValorMoeda)), ("@t", Dinheiro.ParaCentavos(s.Taxas)),
                ("@tot", Dinheiro.ParaCentavos(s.Total)));

        public static void Excluir(int id) => Db.Executar("DELETE FROM cambio_simulacoes WHERE id=@id;", ("@id", id));
    }
}
