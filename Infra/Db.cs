using System.IO;
using System.Data.SQLite;
using System.Globalization;

namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Acesso ao SQLite. Cada operação abre e fecha a própria conexão (o arquivo é local, é rápido)
    /// e todo comando usa parâmetros — nada de concatenar valores no SQL.
    ///
    /// Convenções do banco:
    ///  • Valores em dinheiro são INTEGER em centavos (sem erro de arredondamento).
    ///  • Datas são TEXT no formato yyyy-MM-dd.
    ///  • Quantidades e cotações de cripto são TEXT com decimal invariável (precisam de 8+ casas).
    /// </summary>
    public static class Db
    {
        private const int VersaoSchema = 8;

        public static string ConnectionString =>
            new SQLiteConnectionStringBuilder
            {
                DataSource = Ambiente.CaminhoBanco,
                Version = 3,
                ForeignKeys = true,
                Pooling = false
            }.ToString();

        public static SQLiteConnection Abrir()
        {
            var conexao = new SQLiteConnection(ConnectionString);
            conexao.Open();
            return conexao;
        }

        // ---------------------------------------------------------------- comandos

        /// <summary>Avisa que algo foi gravado no banco (usado para mandar o resumo novo ao celular).</summary>
        public static event Action AoAlterar;
        private static void Alterou()
        {
            try { AoAlterar?.Invoke(); } catch { }
        }

        public static int Executar(string sql, params (string Nome, object Valor)[] parametros)
        {
            int n;
            using (var conexao = Abrir())
            using (var cmd = Criar(conexao, sql, parametros))
                n = cmd.ExecuteNonQuery();
            if (n > 0) Alterou();
            return n;
        }

        public static long Inserir(string sql, params (string Nome, object Valor)[] parametros)
        {
            long id;
            using (var conexao = Abrir())
            using (var cmd = Criar(conexao, sql, parametros))
            {
                cmd.ExecuteNonQuery();
                id = conexao.LastInsertRowId;
            }
            Alterou();
            return id;
        }

        public static object Escalar(string sql, params (string Nome, object Valor)[] parametros)
        {
            using var conexao = Abrir();
            using var cmd = Criar(conexao, sql, parametros);
            object r = cmd.ExecuteScalar();
            return r == DBNull.Value ? null : r;
        }

        public static long EscalarLong(string sql, params (string Nome, object Valor)[] parametros)
        {
            object r = Escalar(sql, parametros);
            return r == null ? 0 : Convert.ToInt64(r, CultureInfo.InvariantCulture);
        }

        public static List<T> Consultar<T>(string sql, Func<SQLiteDataReader, T> mapear, params (string Nome, object Valor)[] parametros)
        {
            var lista = new List<T>();
            using var conexao = Abrir();
            using var cmd = Criar(conexao, sql, parametros);
            using var leitor = cmd.ExecuteReader();
            while (leitor.Read())
                lista.Add(mapear(leitor));
            return lista;
        }

        /// <summary>Executa várias operações numa transação: ou tudo grava, ou nada grava.</summary>
        public static void EmTransacao(Action<SQLiteConnection, SQLiteTransaction> acao)
        {
            using var conexao = Abrir();
            using var transacao = conexao.BeginTransaction();
            try
            {
                acao(conexao, transacao);
                transacao.Commit();
            }
            catch
            {
                transacao.Rollback();
                throw;
            }
            Alterou();
        }

        public static SQLiteCommand Criar(SQLiteConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
        {
            var cmd = conexao.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (nome, valor) in parametros)
                cmd.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
            return cmd;
        }

        public static long InserirNa(SQLiteConnection conexao, SQLiteTransaction transacao, string sql, params (string Nome, object Valor)[] parametros)
        {
            using var cmd = Criar(conexao, sql, parametros);
            cmd.Transaction = transacao;
            cmd.ExecuteNonQuery();
            return conexao.LastInsertRowId;
        }

        public static int ExecutarNa(SQLiteConnection conexao, SQLiteTransaction transacao, string sql, params (string Nome, object Valor)[] parametros)
        {
            using var cmd = Criar(conexao, sql, parametros);
            cmd.Transaction = transacao;
            return cmd.ExecuteNonQuery();
        }

        // ---------------------------------------------------------------- conversões

        public static string Data(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public static object DataOuNulo(DateTime? d) => d.HasValue ? Data(d.Value) : null;
        public static object IdOuNulo(int? id) => id.HasValue && id.Value > 0 ? id.Value : null;
        public static string Dec(decimal v) => v.ToString(CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- criação do banco

        public static void Inicializar()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Ambiente.CaminhoBanco));

            using var conexao = Abrir();
            long versao;
            using (var cmd = Criar(conexao, "PRAGMA user_version;"))
                versao = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);

            if (versao < 1)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV1))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                CriarDadosIniciais(conexao, transacao);
                transacao.Commit();
            }

            if (versao < 2)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV2))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            if (versao < 3)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV3))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            if (versao < 4)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV4))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            if (versao < 5)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV5))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            if (versao < 6)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV6))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            if (versao < 7)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV7))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            if (versao < 8)
            {
                using var transacao = conexao.BeginTransaction();
                using (var cmd = Criar(conexao, SchemaV8))
                {
                    cmd.Transaction = transacao;
                    cmd.ExecuteNonQuery();
                }
                transacao.Commit();
            }

            // Futuras alterações de estrutura entram aqui: if (versao < 9) { ... }

            // Só grava quando a estrutura mudou: assim abrir o programa não altera o arquivo (importante para a sincronização)
            if (versao < VersaoSchema)
                using (var cmd = Criar(conexao, $"PRAGMA user_version = {VersaoSchema};"))
                    cmd.ExecuteNonQuery();
        }

        private const string SchemaV1 = @"
CREATE TABLE IF NOT EXISTS config (
    chave TEXT PRIMARY KEY,
    valor TEXT
);

CREATE TABLE IF NOT EXISTS contas_bancarias (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    nome          TEXT    NOT NULL,
    tipo          TEXT    NOT NULL,
    saldo_inicial INTEGER NOT NULL DEFAULT 0,
    ativa         INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS categorias (
    id             INTEGER PRIMARY KEY AUTOINCREMENT,
    nome           TEXT    NOT NULL,
    tipo           TEXT    NOT NULL CHECK (tipo IN ('D','R')),
    cor            TEXT    NOT NULL DEFAULT '#6E9BFF',
    limite_mensal  INTEGER
);

CREATE TABLE IF NOT EXISTS subcategorias (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    categoria_id  INTEGER NOT NULL REFERENCES categorias(id) ON DELETE CASCADE,
    nome          TEXT    NOT NULL
);

CREATE TABLE IF NOT EXISTS lancamentos (
    id               INTEGER PRIMARY KEY AUTOINCREMENT,
    data             TEXT    NOT NULL,
    tipo             TEXT    NOT NULL CHECK (tipo IN ('R','D','T')),
    descricao        TEXT    NOT NULL,
    categoria_id     INTEGER REFERENCES categorias(id),
    subcategoria_id  INTEGER REFERENCES subcategorias(id),
    conta_id         INTEGER NOT NULL REFERENCES contas_bancarias(id),
    conta_destino_id INTEGER REFERENCES contas_bancarias(id),
    valor            INTEGER NOT NULL,
    efetivado        INTEGER NOT NULL DEFAULT 1,
    obs              TEXT,
    grupo            TEXT,
    conta_pagar_id   INTEGER
);
CREATE INDEX IF NOT EXISTS ix_lancamentos_data ON lancamentos(data);

CREATE TABLE IF NOT EXISTS contas_pagar (
    id               INTEGER PRIMARY KEY AUTOINCREMENT,
    descricao        TEXT    NOT NULL,
    categoria_id     INTEGER REFERENCES categorias(id),
    subcategoria_id  INTEGER REFERENCES subcategorias(id),
    conta_id         INTEGER REFERENCES contas_bancarias(id),
    vencimento       TEXT    NOT NULL,
    valor            INTEGER NOT NULL,
    fixa             INTEGER NOT NULL DEFAULT 0,
    grupo            TEXT,
    pago_em          TEXT,
    encargos         INTEGER,
    valor_pago       INTEGER,
    lancamento_id    INTEGER,
    obs              TEXT
);
CREATE INDEX IF NOT EXISTS ix_contas_pagar_venc ON contas_pagar(vencimento);

CREATE TABLE IF NOT EXISTS receita_prevista (
    ano   INTEGER NOT NULL,
    mes   INTEGER NOT NULL,
    valor INTEGER NOT NULL,
    PRIMARY KEY (ano, mes)
);

CREATE TABLE IF NOT EXISTS cripto_ativos (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    simbolo       TEXT NOT NULL,
    nome          TEXT NOT NULL,
    coingecko_id  TEXT NOT NULL UNIQUE,
    cotacao       TEXT,
    cotacao_em    TEXT
);

CREATE TABLE IF NOT EXISTS cripto_transacoes (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    ativo_id        INTEGER NOT NULL REFERENCES cripto_ativos(id),
    data            TEXT    NOT NULL,
    tipo            TEXT    NOT NULL CHECK (tipo IN ('C','V')),
    quantidade      TEXT    NOT NULL,
    preco_unitario  TEXT    NOT NULL,
    taxa            INTEGER NOT NULL DEFAULT 0,
    obs             TEXT
);

CREATE TABLE IF NOT EXISTS cambio_simulacoes (
    id           INTEGER PRIMARY KEY AUTOINCREMENT,
    data         TEXT    NOT NULL,
    moeda        TEXT    NOT NULL,
    operacao     TEXT    NOT NULL,
    cotacao      TEXT    NOT NULL,
    iof          TEXT    NOT NULL,
    valor_moeda  TEXT    NOT NULL,
    taxas        INTEGER NOT NULL,
    total        INTEGER NOT NULL
);
";

        /// <summary>Versão 2: investimentos (renda fixa, ações e FIIs).</summary>
        private const string SchemaV2 = @"
CREATE TABLE IF NOT EXISTS investimentos (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    nome            TEXT    NOT NULL,
    tipo            TEXT    NOT NULL,
    instituicao     TEXT,
    data_aplicacao  TEXT    NOT NULL,
    taxa            TEXT,
    vencimento      TEXT,
    liquidez_diaria INTEGER NOT NULL DEFAULT 0,
    valor_atual     INTEGER NOT NULL DEFAULT 0,
    atualizado_em   TEXT,
    ativo           INTEGER NOT NULL DEFAULT 1,
    obs             TEXT
);

-- Aplicações (A) e resgates (R). conta_id = conta bancária de onde saiu / para onde voltou o dinheiro.
CREATE TABLE IF NOT EXISTS investimentos_mov (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    investimento_id INTEGER NOT NULL REFERENCES investimentos(id) ON DELETE CASCADE,
    data            TEXT    NOT NULL,
    tipo            TEXT    NOT NULL CHECK (tipo IN ('A','R')),
    valor           INTEGER NOT NULL,
    conta_id        INTEGER REFERENCES contas_bancarias(id)
);

-- Histórico do valor atual (para calcular quanto rendeu em cada mês).
CREATE TABLE IF NOT EXISTS investimentos_saldos (
    investimento_id INTEGER NOT NULL REFERENCES investimentos(id) ON DELETE CASCADE,
    data            TEXT    NOT NULL,
    valor           INTEGER NOT NULL,
    PRIMARY KEY (investimento_id, data)
);

-- Compras (C) e vendas (V) de ações e FIIs. total = valor em centavos que saiu/entrou na conta.
CREATE TABLE IF NOT EXISTS acoes_transacoes (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    ticker      TEXT    NOT NULL,
    data        TEXT    NOT NULL,
    tipo        TEXT    NOT NULL CHECK (tipo IN ('C','V')),
    quantidade  TEXT    NOT NULL,
    preco       TEXT    NOT NULL,
    taxa        INTEGER NOT NULL DEFAULT 0,
    total       INTEGER NOT NULL,
    conta_id    INTEGER REFERENCES contas_bancarias(id),
    obs         TEXT
);

-- Dividendos / rendimentos. Também viram uma Receita em Lançamentos (lancamento_id).
CREATE TABLE IF NOT EXISTS acoes_proventos (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    ticker        TEXT    NOT NULL,
    data          TEXT    NOT NULL,
    valor         INTEGER NOT NULL,
    conta_id      INTEGER REFERENCES contas_bancarias(id),
    lancamento_id INTEGER,
    obs           TEXT
);

CREATE TABLE IF NOT EXISTS acoes_cotacoes (
    ticker      TEXT PRIMARY KEY,
    nome        TEXT,
    preco       TEXT,
    cotacao_em  TEXT
);
";

        /// <summary>Versão 3: forma de pagamento e cartões de crédito.</summary>
        private const string SchemaV3 = @"
ALTER TABLE lancamentos  ADD COLUMN forma_pagamento TEXT;
ALTER TABLE contas_pagar ADD COLUMN forma_pagamento TEXT;

CREATE TABLE IF NOT EXISTS cartoes (
    id                 INTEGER PRIMARY KEY AUTOINCREMENT,
    nome               TEXT    NOT NULL,
    cor                TEXT    NOT NULL DEFAULT '#8A05BE',
    limite             INTEGER NOT NULL DEFAULT 0,
    dia_fechamento     INTEGER NOT NULL,
    dia_vencimento     INTEGER NOT NULL,
    conta_pagamento_id INTEGER REFERENCES contas_bancarias(id),
    ativo              INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS cartao_compras (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    cartao_id       INTEGER NOT NULL REFERENCES cartoes(id) ON DELETE CASCADE,
    data            TEXT    NOT NULL,
    descricao       TEXT    NOT NULL,
    categoria_id    INTEGER REFERENCES categorias(id),
    subcategoria_id INTEGER REFERENCES subcategorias(id),
    valor_total     INTEGER NOT NULL,
    parcelas        INTEGER NOT NULL DEFAULT 1,
    obs             TEXT
);

-- Cada parcela cai numa fatura (mes = 'yyyy-MM' do fechamento) e entra nos gastos daquele mês.
CREATE TABLE IF NOT EXISTS cartao_parcelas (
    id        INTEGER PRIMARY KEY AUTOINCREMENT,
    compra_id INTEGER NOT NULL REFERENCES cartao_compras(id) ON DELETE CASCADE,
    numero    INTEGER NOT NULL,
    valor     INTEGER NOT NULL,
    fatura    TEXT    NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_cartao_parcelas_fatura ON cartao_parcelas(fatura);

-- Pagamento da fatura: tira o dinheiro da conta (não é despesa de novo, as compras já foram).
CREATE TABLE IF NOT EXISTS cartao_faturas (
    cartao_id       INTEGER NOT NULL REFERENCES cartoes(id) ON DELETE CASCADE,
    mes             TEXT    NOT NULL,
    pago_em         TEXT,
    valor_pago      INTEGER,
    conta_id        INTEGER REFERENCES contas_bancarias(id),
    forma_pagamento TEXT,
    PRIMARY KEY (cartao_id, mes)
);
";

        /// <summary>Versão 4: importação de extratos.</summary>
        /// <summary>Versão 8: app do celular (arquivos JSON na nuvem).</summary>
        private const string SchemaV8 = @"
-- id do celular nas compras de cartão (nos lançamentos fica em id_externo = 'app:<id>')
ALTER TABLE cartao_compras ADD COLUMN app_id TEXT;
-- arquivos do celular já processados (situacao: ok ou erro), para não importar duas vezes
CREATE TABLE IF NOT EXISTS celular_app (
    id       TEXT PRIMARY KEY,
    situacao TEXT NOT NULL,
    motivo   TEXT,
    data     TEXT NOT NULL
);";

        /// <summary>Versão 7: respostas do formulário do celular já importadas (trava contra duplicado).</summary>
        private const string SchemaV7 = @"
CREATE TABLE IF NOT EXISTS sincronizados (chave TEXT PRIMARY KEY);";

        /// <summary>Versão 6: rendimento automático da renda fixa (indexador + taxas do Banco Central).</summary>
        private const string SchemaV6 = @"
-- indexador: manual, cdi, selic, ipca, pre, poupanca. indice_taxa: 100 (= 100% do CDI), 6.5 (= IPCA + 6,5% a.a.), 12.5 (= 12,5% a.a.)
ALTER TABLE investimentos ADD COLUMN indexador TEXT NOT NULL DEFAULT 'manual';
ALTER TABLE investimentos ADD COLUMN indice_taxa TEXT;

-- Taxas baixadas do Banco Central (SGS): 12 = CDI diário, 11 = Selic diária, 433 = IPCA mensal. valor em % (texto invariante).
CREATE TABLE IF NOT EXISTS taxas_bcb (
    serie INTEGER NOT NULL,
    data  TEXT    NOT NULL,
    valor TEXT    NOT NULL,
    PRIMARY KEY (serie, data)
);";

        /// <summary>Versão 5: metas de economia.</summary>
        private const string SchemaV5 = @"
-- prazo = primeiro dia do mês limite; investimento_id = caixinha/aplicação que guarda o dinheiro (saldo acompanhado sozinho)
CREATE TABLE IF NOT EXISTS metas (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    nome            TEXT    NOT NULL,
    alvo            INTEGER NOT NULL,
    prazo           TEXT,
    cor             TEXT    NOT NULL DEFAULT '#3DCB8E',
    investimento_id INTEGER REFERENCES investimentos(id) ON DELETE SET NULL,
    criada_em       TEXT    NOT NULL,
    arquivada       INTEGER NOT NULL DEFAULT 0
);

-- Dinheiro guardado à mão (positivo) ou retirado (negativo) das metas sem investimento ligado
CREATE TABLE IF NOT EXISTS metas_mov (
    id      INTEGER PRIMARY KEY AUTOINCREMENT,
    meta_id INTEGER NOT NULL REFERENCES metas(id) ON DELETE CASCADE,
    data    TEXT    NOT NULL,
    valor   INTEGER NOT NULL
);";

        private const string SchemaV4 = @"
-- Identificador do lançamento no extrato do banco (evita importar duas vezes)
ALTER TABLE lancamentos ADD COLUMN id_externo TEXT;
CREATE INDEX IF NOT EXISTS ix_lancamentos_id_externo ON lancamentos(id_externo);

-- Categorias aprendidas: texto da descrição (normalizado) → categoria escolhida pelo usuário
CREATE TABLE IF NOT EXISTS regras_categoria (
    chave           TEXT PRIMARY KEY,
    categoria_id    INTEGER NOT NULL REFERENCES categorias(id) ON DELETE CASCADE,
    subcategoria_id INTEGER REFERENCES subcategorias(id) ON DELETE SET NULL,
    usos            INTEGER NOT NULL DEFAULT 1
);
";

        private static void CriarDadosIniciais(SQLiteConnection c, SQLiteTransaction t)
        {
            void Cat(string nome, string tipo, string cor, params string[] subs)
            {
                long id = InserirNa(c, t, "INSERT INTO categorias (nome, tipo, cor) VALUES (@n, @t, @c);",
                    ("@n", nome), ("@t", tipo), ("@c", cor));
                foreach (string s in subs)
                    InserirNa(c, t, "INSERT INTO subcategorias (categoria_id, nome) VALUES (@c, @n);", ("@c", id), ("@n", s));
            }

            Cat("Moradia", "D", "#6E9BFF", "Aluguel", "Condomínio", "Energia", "Água", "Internet");
            Cat("Alimentação", "D", "#3DCB8E", "Mercado", "Restaurantes", "Delivery");
            Cat("Transporte", "D", "#F5B33F", "Combustível", "Manutenção", "Impostos");
            Cat("Saúde", "D", "#FF7A66", "Farmácia", "Academia", "Plano de saúde");
            Cat("Lazer", "D", "#B78CFF", "Viagens", "Streaming", "Passeios");
            Cat("Cartão", "D", "#4FC6D8", "Fatura");
            Cat("Outros", "D", "#8A93A3", "Diversos");
            Cat("Salário", "R", "#3DCB8E", "Mensal", "13º", "Férias");
            Cat("Serviços", "R", "#6E9BFF", "Freelance");
            Cat("Rendimentos", "R", "#F5B33F", "Poupança", "Investimentos");

            void Ativo(string simbolo, string nome, string id) =>
                InserirNa(c, t, "INSERT INTO cripto_ativos (simbolo, nome, coingecko_id) VALUES (@s, @n, @i);",
                    ("@s", simbolo), ("@n", nome), ("@i", id));

            Ativo("BTC", "Bitcoin", "bitcoin");
            Ativo("ETH", "Ethereum", "ethereum");
            Ativo("SOL", "Solana", "solana");
            Ativo("BNB", "BNB", "binancecoin");
            Ativo("XRP", "XRP", "ripple");
            Ativo("ADA", "Cardano", "cardano");
            Ativo("USDT", "Tether", "tether");
            Ativo("USDC", "USD Coin", "usd-coin");

            void Cfg(string k, string v) =>
                InserirNa(c, t, "INSERT OR REPLACE INTO config (chave, valor) VALUES (@k, @v);", ("@k", k), ("@v", v));

            Cfg("tema", "escuro");
            Cfg("multa_pct", "2");
            Cfg("juros_dia_pct", "0.033");
            Cfg("iof_pct", "3.5");
            Cfg("backup_ao_fechar", "1");
            Cfg("backup_manter", "10");
            Cfg("backup_pasta", Ambiente.PastaBackupPadrao);
        }
    }

    /// <summary>Leitura tipada das colunas do SQLite.</summary>
    public static class LeitorExtensoes
    {
        private static int Ord(SQLiteDataReader r, string col) => r.GetOrdinal(col);

        public static bool Nulo(this SQLiteDataReader r, string col) => r.IsDBNull(Ord(r, col));

        public static string Str(this SQLiteDataReader r, string col) =>
            r.Nulo(col) ? null : Convert.ToString(r.GetValue(Ord(r, col)), CultureInfo.InvariantCulture);

        public static int Int(this SQLiteDataReader r, string col) =>
            r.Nulo(col) ? 0 : Convert.ToInt32(r.GetValue(Ord(r, col)), CultureInfo.InvariantCulture);

        public static int? IntN(this SQLiteDataReader r, string col) =>
            r.Nulo(col) ? null : Convert.ToInt32(r.GetValue(Ord(r, col)), CultureInfo.InvariantCulture);

        public static long Long(this SQLiteDataReader r, string col) =>
            r.Nulo(col) ? 0 : Convert.ToInt64(r.GetValue(Ord(r, col)), CultureInfo.InvariantCulture);

        public static bool Bool(this SQLiteDataReader r, string col) => r.Long(col) != 0;

        /// <summary>Coluna em centavos → decimal em reais.</summary>
        public static decimal Reais(this SQLiteDataReader r, string col) => Dinheiro.DeCentavos(r.Long(col));

        public static decimal? ReaisN(this SQLiteDataReader r, string col) =>
            r.Nulo(col) ? null : Dinheiro.DeCentavos(r.Long(col));

        /// <summary>Coluna TEXT com decimal invariável.</summary>
        public static decimal Dec(this SQLiteDataReader r, string col)
        {
            string s = r.Str(col);
            return decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal v) ? v : 0m;
        }

        public static DateTime Data(this SQLiteDataReader r, string col) =>
            DateTime.ParseExact(r.Str(col), "yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static DateTime? DataN(this SQLiteDataReader r, string col) =>
            r.Nulo(col) ? null : r.Data(col);
    }
}
