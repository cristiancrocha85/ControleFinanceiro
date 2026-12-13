using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Calcula sozinho o valor da renda fixa (CDB, Tesouro, LCI/LCA, caixinhas) com as taxas oficiais
    /// do Banco Central: CDI e Selic de cada dia útil e IPCA de cada mês.
    /// O valor é BRUTO (antes do Imposto de Renda), como o "valor aplicado + rendimento" que os bancos mostram.
    /// </summary>
    public static class RendimentoServico
    {
        private const int SerieCdi = 12, SerieSelic = 11, SerieIpca = 433;

        public static readonly (string Codigo, string Nome)[] Indexadores =
        {
            ("manual", "Manual (eu atualizo o valor)"),
            ("cdi", "% do CDI"),
            ("selic", "% da Selic (Tesouro Selic)"),
            ("ipca", "IPCA + taxa"),
            ("pre", "Prefixado"),
            ("poupanca", "Poupança")
        };

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        /// <summary>Texto da taxa para mostrar na lista, ex.: "110% do CDI", "IPCA + 6,5%", "12,5% a.a.".</summary>
        public static string DescreverTaxa(string indexador, decimal? taxa)
        {
            string t = taxa.HasValue ? taxa.Value.ToString("0.##", Dinheiro.PtBr) : "?";
            return indexador switch
            {
                "cdi" => $"{t}% do CDI",
                "selic" => taxa == 100 ? "Selic" : $"{t}% da Selic",
                "ipca" => $"IPCA + {t}%",
                "pre" => $"{t}% a.a.",
                "poupanca" => "Poupança",
                _ => null
            };
        }

        // ================================================================ taxas do Banco Central

        private static List<(DateTime Data, decimal Valor)> Serie(int serie) =>
            Db.Consultar("SELECT data, valor FROM taxas_bcb WHERE serie=@s ORDER BY data;",
                r => (r.Data("data"), r.Dec("valor")), ("@s", serie));

        /// <summary>Baixa do Banco Central o que falta da série (antes do que já tem e depois do último dia salvo).</summary>
        private static async Task BaixarAsync(int serie, DateTime desde)
        {
            var datas = Db.Consultar("SELECT MIN(data) AS a, MAX(data) AS b FROM taxas_bcb WHERE serie=@s;",
                r => (Min: r.DataN("a"), Max: r.DataN("b")), ("@s", serie)).First();
            DateTime hoje = DateTime.Today;
            var faixas = new List<(DateTime De, DateTime Ate)>();
            if (datas.Min == null) faixas.Add((desde, hoje));
            else
            {
                if (desde < datas.Min.Value) faixas.Add((desde, datas.Min.Value.AddDays(-1)));
                if (datas.Max.Value < hoje) faixas.Add((datas.Max.Value.AddDays(1), hoje));
            }

            foreach (var (de, ate) in faixas)
            {
                // O Banco Central aceita no máximo 10 anos por consulta: baixa em blocos de 5 anos
                for (DateTime ini = de; ini <= ate; ini = ini.AddYears(5))
                {
                    DateTime fim = ini.AddYears(5).AddDays(-1) < ate ? ini.AddYears(5).AddDays(-1) : ate;
                    string url = $"https://api.bcb.gov.br/dados/serie/bcdata.sgs.{serie}/dados?formato=json" +
                                 $"&dataInicial={ini:dd/MM/yyyy}&dataFinal={fim:dd/MM/yyyy}";
                    using var resp = await Http.GetAsync(url);
                    if (!resp.IsSuccessStatusCode) continue; // período sem dados ainda (ex.: hoje)
                    string json = await resp.Content.ReadAsStringAsync();
                    if (!json.TrimStart().StartsWith("[")) continue;
                    using var doc = JsonDocument.Parse(json);
                    var linhas = new List<(string Data, string Valor)>();
                    foreach (var e in doc.RootElement.EnumerateArray())
                    {
                        if (!DateTime.TryParseExact(e.GetProperty("data").GetString(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                            continue;
                        string v = e.GetProperty("valor").GetString();
                        if (!decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) continue;
                        linhas.Add((Db.Data(d), v));
                    }
                    if (linhas.Count == 0) continue;
                    Db.EmTransacao((con, tr) =>
                    {
                        foreach (var (d, v) in linhas)
                            Db.ExecutarNa(con, tr, "INSERT OR REPLACE INTO taxas_bcb (serie, data, valor) VALUES (@s, @d, @v);",
                                ("@s", serie), ("@d", d), ("@v", v));
                    });
                }
            }
        }

        // ================================================================ atualização

        public static bool AtualizadoHoje => ConfigRepo.Ler("rendimentos_em") == Db.Data(DateTime.Today);

        /// <summary>
        /// Baixa as taxas que faltam e recalcula todas as aplicações automáticas.
        /// Devolve um texto de situação para mostrar na tela.
        /// </summary>
        public static async Task<string> AtualizarAsync()
        {
            var automaticas = RendaFixaRepo.Listar().Where(i => i.Automatico).ToList();
            if (automaticas.Count == 0) return null;

            DateTime inicio = automaticas.Select(i =>
            {
                var m = RendaFixaRepo.Movimentos(i.Id);
                return m.Count > 0 ? m.Min(x => x.Data) : i.DataAplicacao;
            }).Min();
            inicio = new DateTime(inicio.Year, inicio.Month, 1);

            string erro = null;
            try
            {
                await BaixarAsync(SerieCdi, inicio); // o CDI também serve de calendário de dias úteis
                if (automaticas.Any(i => i.Indexador is "selic" or "poupanca")) await BaixarAsync(SerieSelic, inicio);
                if (automaticas.Any(i => i.Indexador == "ipca")) await BaixarAsync(SerieIpca, inicio.AddMonths(-1));
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
            {
                erro = "sem conexão com o Banco Central";
            }

            DateTime? ate = RecalcularTodas();
            if (erro == null) ConfigRepo.Gravar("rendimentos_em", Db.Data(DateTime.Today));
            return ate == null
                ? "Rendimentos: " + (erro ?? "ainda sem taxas do Banco Central")
                : $"Rendimentos calculados até {ate:dd/MM/yyyy} (taxas do Banco Central)" + (erro != null ? " · " + erro : "");
        }

        /// <summary>Recalcula com as taxas já salvas (sem internet). Usado depois de aplicar/resgatar.</summary>
        public static DateTime? RecalcularTodas()
        {
            var cdi = Serie(SerieCdi);
            if (cdi.Count == 0) return null;
            var selic = Serie(SerieSelic).ToDictionary(x => x.Data, x => x.Valor);
            var ipca = Serie(SerieIpca).ToDictionary(x => (x.Data.Year, x.Data.Month), x => x.Valor);
            DateTime? ultimo = null;
            foreach (var i in RendaFixaRepo.Listar().Where(i => i.Automatico))
            {
                var r = Calcular(i, cdi, selic, ipca);
                if (r == null) continue;
                RendaFixaRepo.GravarCalculo(i.Id, r.Value.Valor, r.Value.Ate, r.Value.Historico);
                ultimo = r.Value.Ate;
            }
            return ultimo;
        }

        public static void Recalcular(int investimentoId)
        {
            var i = RendaFixaRepo.Obter(investimentoId);
            if (i == null || !i.Automatico || !i.Ativo) return;
            var cdi = Serie(SerieCdi);
            if (cdi.Count == 0) return;
            var r = Calcular(i, cdi, Serie(SerieSelic).ToDictionary(x => x.Data, x => x.Valor),
                Serie(SerieIpca).ToDictionary(x => (x.Data.Year, x.Data.Month), x => x.Valor));
            if (r != null) RendaFixaRepo.GravarCalculo(i.Id, r.Value.Valor, r.Value.Ate, r.Value.Historico);
        }

        // ================================================================ cálculo

        /// <summary>
        /// Simula a aplicação dia útil a dia útil: cada aplicação entra no dia (ou no próximo dia útil),
        /// cada resgate sai no dia, e o saldo rende a taxa daquele dia.
        /// </summary>
        private static (decimal Valor, DateTime Ate, List<(DateTime, decimal)> Historico)? Calcular(
            Investimento inv, List<(DateTime Data, decimal Valor)> cdi,
            Dictionary<DateTime, decimal> selic, Dictionary<(int, int), decimal> ipca)
        {
            var movs = RendaFixaRepo.Movimentos(inv.Id);
            if (movs.Count == 0) return null;
            decimal taxa = inv.IndiceTaxa ?? (inv.Indexador is "cdi" or "selic" ? 100m : 0m);
            DateTime primeiro = movs[0].Data;

            // Dias úteis por mês (para dividir o IPCA do mês pelos dias úteis)
            var duMes = cdi.GroupBy(d => (d.Data.Year, d.Data.Month)).ToDictionary(g => g.Key, g => g.Count());
            decimal ultimoIpca = ipca.Count > 0 ? ipca.OrderBy(x => x.Key).Last().Value : 0m;
            double fatorPre = Math.Pow(1 + (double)taxa / 100.0, 1.0 / 252.0);

            decimal saldo = 0m;
            int m = 0;
            var historico = new List<(DateTime, decimal)>();
            DateTime? ate = null;
            var dias = cdi.Where(d => d.Data >= primeiro).ToList();

            for (int k = 0; k < dias.Count; k++)
            {
                var (dia, taxaCdi) = dias[k];
                while (m < movs.Count && movs[m].Data <= dia)
                {
                    saldo = movs[m].Tipo == "A" ? saldo + movs[m].Valor : Math.Max(0m, saldo - movs[m].Valor);
                    m++;
                }

                double fator = 1.0;
                switch (inv.Indexador)
                {
                    case "cdi":
                        fator = 1 + (double)taxaCdi / 100.0 * (double)taxa / 100.0;
                        break;
                    case "selic":
                        fator = 1 + (double)(selic.TryGetValue(dia, out var s) ? s : taxaCdi) / 100.0 * (double)taxa / 100.0;
                        break;
                    case "pre":
                        fator = fatorPre;
                        break;
                    case "ipca":
                    {
                        decimal mes = ipca.TryGetValue((dia.Year, dia.Month), out var v) ? v : ultimoIpca;
                        // No mês corrente (ainda incompleto) usa a média de 21 dias úteis
                        bool mesCorrente = dia.Year == DateTime.Today.Year && dia.Month == DateTime.Today.Month;
                        int du = !mesCorrente && duMes.TryGetValue((dia.Year, dia.Month), out int n) ? n : 21;
                        fator = fatorPre * Math.Pow(1 + (double)mes / 100.0, 1.0 / Math.Max(1, du));
                        break;
                    }
                    case "poupanca":
                    {
                        // Selic acima de 8,5% a.a.: 0,5% ao mês. Abaixo: 70% da Selic. (A TR, quase zero, é ignorada.)
                        double selicDia = (double)(selic.TryGetValue(dia, out var sd) ? sd : taxaCdi) / 100.0;
                        double selicAno = Math.Pow(1 + selicDia, 252) - 1;
                        double poupAno = selicAno > 0.085 ? Math.Pow(1.005, 12) - 1 : 0.7 * selicAno;
                        fator = Math.Pow(1 + poupAno, 1.0 / 252.0);
                        break;
                    }
                }
                saldo = Math.Round(saldo * (decimal)fator, 8);
                ate = dia;

                bool fimDoMes = k == dias.Count - 1 || dias[k + 1].Data.Month != dia.Month;
                if (fimDoMes) historico.Add((dia, Math.Round(saldo, 2)));
            }

            // Movimentos depois do último dia com taxa (ex.: aplicação feita hoje)
            for (; m < movs.Count; m++)
                saldo = movs[m].Tipo == "A" ? saldo + movs[m].Valor : Math.Max(0m, saldo - movs[m].Valor);

            DateTime ref_ = ate ?? movs[0].Data;
            DateTime ultimaData = movs.Last().Data > ref_ ? movs.Last().Data : ref_;
            decimal final = Math.Round(saldo, 2);
            historico.RemoveAll(h => h.Item1 >= ultimaData);
            historico.Add((ultimaData, final));
            return (final, ultimaData, historico);
        }
    }
}
