using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>Relatório anual: categoria × mês, comparação com o ano anterior e PDF.</summary>
    public class RelatoriosViewModel : PaginaBase
    {
        public RelatoriosViewModel(MainViewModel principal) : base(principal)
        {
            Modos = new List<Opcao>
            {
                new Opcao("D", "Despesas por categoria"),
                new Opcao("R", "Receitas por categoria"),
                new Opcao("res", "Resultado mês a mês")
            };
            _modo = Modos[0];
            Meses = Enumerable.Range(1, 12).Select(Dinheiro.NomeMesCurto).ToList();
            AbrirCelulaCommand = new RelayCommand(p => { if (p is CelulaRelatorio c) AbrirCelula(c); });
            PdfCommand = new RelayCommand(SalvarPdf);
        }

        public override string Titulo => "Relatório anual";
        public override string Subtitulo => "Para onde foi o dinheiro em cada mês do ano";
        public override bool UsaMes => false;

        public List<Opcao> Modos { get; }
        private Opcao _modo;
        public Opcao Modo { get => _modo; set { if (Set(ref _modo, value) && value != null) Montar(); } }

        public List<int> Anos { get; private set; } = new List<int>();
        private int _ano = DateTime.Today.Year;
        public int Ano { get => _ano; set { if (Set(ref _ano, value)) Montar(); } }

        public List<string> Meses { get; }
        public string ColunaTotal => $"Total {Ano}";
        public string ColunaVs => $"vs {Ano - 1}";

        public List<IndicadorRelatorio> Indicadores { get; private set; } = new List<IndicadorRelatorio>();
        public List<LinhaRelatorio> Linhas { get; private set; } = new List<LinhaRelatorio>();
        public bool SemDados => Linhas.Count == 0;
        public string Nota { get; private set; }

        public RelayCommand AbrirCelulaCommand { get; }
        public RelayCommand PdfCommand { get; }

        public override void Carregar()
        {
            Anos = RelatorioRepo.Anos();
            if (!Anos.Contains(_ano)) _ano = Anos[0];
            OnPropertyChanged(nameof(Anos));
            OnPropertyChanged(nameof(Ano));
            Montar();
        }

        // ================================================================ montagem

        /// <summary>Até onde o ano conta: hoje (ano atual) ou 31/12. O ano anterior é comparado no mesmo período.</summary>
        private DateTime FimPeriodo => Ano == DateTime.Today.Year ? DateTime.Today : new DateTime(Ano, 12, 31);
        private int MesesContados => Ano == DateTime.Today.Year ? DateTime.Today.Month : 12;

        private void Montar()
        {
            var de = new DateTime(Ano, 1, 1);
            var ate = FimPeriodo;
            var deAnt = de.AddYears(-1);
            var ateAnt = ate.AddYears(-1);

            if (Modo?.Valor == "res") MontarResultado(de, ate, deAnt, ateAnt);
            else MontarCategorias(Modo?.Valor ?? "D", de, ate, deAnt, ateAnt);

            foreach (var n in new[] { nameof(Indicadores), nameof(Linhas), nameof(SemDados), nameof(Nota), nameof(ColunaTotal), nameof(ColunaVs) })
                OnPropertyChanged(n);
        }

        private string TextoCelula(int mes, decimal v) =>
            Ano == DateTime.Today.Year && mes > DateTime.Today.Month ? "—" : v == 0 ? "—" : Dinheiro.Numero(v, 0);

        private static string Variacao(decimal atual, decimal anterior, out decimal? frac)
        {
            frac = null;
            if (anterior == 0) return atual == 0 ? "—" : "novo";
            frac = (atual - anterior) / anterior;
            string s = (Math.Abs(frac.Value) * 100m).ToString("N1", Dinheiro.PtBr) + "%";
            return frac.Value > 0 ? "+" + s : frac.Value < 0 ? "− " + s : "0%";
        }

        private void MontarCategorias(string tipo, DateTime de, DateTime ate, DateTime deAnt, DateTime ateAnt)
        {
            bool despesa = tipo == "D";
            var atual = RelatorioRepo.PorCategoriaMes(tipo, de, ate);
            var anterior = RelatorioRepo.PorCategoriaMes(tipo, deAnt, ateAnt);
            var categorias = CategoriaRepo.Listar(tipo).ToDictionary(c => c.Id);

            var linhas = new List<LinhaRelatorio>();
            foreach (int id in atual.Keys.Union(anterior.Keys))
            {
                atual.TryGetValue(id, out var vals);
                vals ??= new decimal[12];
                decimal total = vals.Sum();
                decimal totalAnt = anterior.TryGetValue(id, out var va) ? va.Sum() : 0m;
                if (total == 0 && totalAnt == 0) continue;

                categorias.TryGetValue(id, out var cat);
                decimal max = vals.Max();
                string vsCat = Variacao(total, totalAnt, out var frac);
                var linha = new LinhaRelatorio
                {
                    Nome = cat?.Nome ?? (id == 0 ? "Sem categoria" : "Categoria excluída"),
                    Cor = cat?.Cor ?? "#8A93A3",
                    TotalValor = total,
                    Total = Dinheiro.Formatar(total),
                    Vs = vsCat,
                    TomVs = frac == null || frac == 0 ? null : (frac > 0) == despesa ? "neg" : "pos",
                    Celulas = Enumerable.Range(1, 12).Select(m => new CelulaRelatorio
                    {
                        Texto = TextoCelula(m, vals[m - 1]),
                        Valor = vals[m - 1],
                        Mes = m,
                        CategoriaId = id > 0 ? id : (int?)null,
                        Clicavel = vals[m - 1] != 0,
                        Fundo = vals[m - 1] > 0 && vals[m - 1] == max ? (despesa ? "neg" : "pos") : null
                    }).ToList()
                };
                linhas.Add(linha);
            }
            linhas = linhas.OrderByDescending(l => l.TotalValor).ThenBy(l => l.Nome).ToList();

            // Linha de total
            decimal totalAno = linhas.Sum(l => l.TotalValor);
            decimal totalAnoAnt = anterior.Values.Sum(v => v.Sum());
            string vsTotal = Variacao(totalAno, totalAnoAnt, out var fracT);
            if (linhas.Count > 0)
                linhas.Add(new LinhaRelatorio
                {
                    Nome = "Total",
                    Cor = null,
                    EhTotal = true,
                    TotalValor = totalAno,
                    Total = Dinheiro.Formatar(totalAno),
                    Vs = vsTotal,
                    TomVs = fracT == null || fracT == 0 ? null : (fracT > 0) == despesa ? "neg" : "pos",
                    Celulas = Enumerable.Range(1, 12).Select(m =>
                    {
                        decimal v = linhas.Sum(l => l.Celulas[m - 1].Valor);
                        return new CelulaRelatorio { Texto = TextoCelula(m, v), Valor = v, Mes = m };
                    }).ToList()
                });
            Linhas = linhas;

            // Indicadores
            string nome = despesa ? "Despesas" : "Receitas";
            var maior = linhas.Where(l => !l.EhTotal).FirstOrDefault();
            decimal dif = totalAno - totalAnoAnt;
            Indicadores = new List<IndicadorRelatorio>
            {
                new IndicadorRelatorio($"{nome} em {Ano}", Dinheiro.Formatar(totalAno),
                    Ano == DateTime.Today.Year ? $"até {DateTime.Today:dd/MM}" : "ano inteiro"),
                new IndicadorRelatorio("Média por mês", Dinheiro.Formatar(totalAno / MesesContados),
                    MesesContados == 1 ? "1 mês" : $"{MesesContados} meses"),
                totalAnoAnt == 0
                    ? new IndicadorRelatorio($"Comparado a {Ano - 1}", "—", $"sem {nome.ToLower()} em {Ano - 1} para comparar")
                    : new IndicadorRelatorio($"Comparado a {Ano - 1}", Variacao(totalAno, totalAnoAnt, out _),
                        $"{Dinheiro.Formatar(Math.Abs(dif))} a {(dif >= 0 ? "mais" : "menos")} no mesmo período",
                        dif == 0 ? null : (dif > 0) == despesa ? "neg" : "pos"),
                maior == null
                    ? new IndicadorRelatorio(despesa ? "Maior gasto" : "Maior fonte", "—", "")
                    : new IndicadorRelatorio(despesa ? "Maior gasto" : "Maior fonte", maior.Nome,
                        $"{Dinheiro.Percentual(totalAno == 0 ? 0 : maior.TotalValor / totalAno)} das {nome.ToLower()} do ano")
            };
            Nota = $"O fundo colorido marca o mês em que cada categoria mais {(despesa ? "gastou" : "recebeu")}. " +
                   "Clique num valor para ver os lançamentos daquele mês" +
                   (despesa ? " (compras no cartão aparecem na tela Cartões)." : ".");
        }

        private void MontarResultado(DateTime de, DateTime ate, DateTime deAnt, DateTime ateAnt)
        {
            decimal[] Somar(Dictionary<int, decimal[]> d)
            {
                var s = new decimal[12];
                foreach (var v in d.Values) for (int i = 0; i < 12; i++) s[i] += v[i];
                return s;
            }
            var rec = Somar(RelatorioRepo.PorCategoriaMes("R", de, ate));
            var desp = Somar(RelatorioRepo.PorCategoriaMes("D", de, ate));
            decimal recAnt = Somar(RelatorioRepo.PorCategoriaMes("R", deAnt, ateAnt)).Sum();
            decimal despAnt = Somar(RelatorioRepo.PorCategoriaMes("D", deAnt, ateAnt)).Sum();
            var res = Enumerable.Range(0, 12).Select(i => rec[i] - desp[i]).ToArray();
            var acum = new decimal[12];
            for (int i = 0; i < 12; i++) acum[i] = (i > 0 ? acum[i - 1] : 0) + res[i];

            bool Futuro(int m) => Ano == DateTime.Today.Year && m > DateTime.Today.Month;

            LinhaRelatorio Linha(string nome, string cor, decimal[] v, decimal anterior, bool maiorEhBom, bool comTom, bool ehTotal = false, bool somaTotal = true)
            {
                decimal total = somaTotal ? v.Sum() : v[MesesContados - 1];
                decimal? frac = null;
                string vs = somaTotal ? Variacao(total, anterior, out frac) : "";
                string tomVs = !somaTotal || frac == null || frac == 0 ? null : (frac > 0) == maiorEhBom ? "pos" : "neg";
                if (comTom && somaTotal)
                {
                    // Resultado pode ser negativo: mostra a diferença em reais, que é mais clara que a porcentagem
                    vs = Dinheiro.ComSinal(total - anterior);
                    tomVs = total == anterior ? null : total > anterior ? "pos" : "neg";
                }
                return new LinhaRelatorio
                {
                    Nome = nome,
                    Cor = cor,
                    EhTotal = ehTotal,
                    TotalValor = total,
                    Total = comTom ? Dinheiro.ComSinal(total) : Dinheiro.Formatar(total),
                    TomTotal = comTom ? (total < 0 ? "neg" : total > 0 ? "pos" : null) : null,
                    Vs = vs,
                    TomVs = tomVs,
                    Celulas = Enumerable.Range(1, 12).Select(m => new CelulaRelatorio
                    {
                        Texto = Futuro(m) ? "—" : v[m - 1] == 0 ? "—" : (comTom && v[m - 1] > 0 ? "+" : "") + Dinheiro.Numero(v[m - 1], 0),
                        Valor = v[m - 1],
                        Mes = m,
                        Tom = comTom && !Futuro(m) ? (v[m - 1] < 0 ? "neg" : v[m - 1] > 0 ? "pos" : null) : null
                    }).ToList()
                };
            }

            Linhas = new List<LinhaRelatorio>
            {
                Linha("Receitas", "#3DCB8E", rec, recAnt, true, false),
                Linha("Despesas", "#FF7A7A", desp, despAnt, false, false),
                Linha("Resultado", null, res, recAnt - despAnt, true, true, ehTotal: true),
                Linha("Acumulado no ano", null, acum, 0, true, true, somaTotal: false)
            };
            if (rec.Sum() == 0 && desp.Sum() == 0) Linhas = new List<LinhaRelatorio>();

            decimal resultado = rec.Sum() - desp.Sum();
            decimal resultadoAnt = recAnt - despAnt;
            int melhor = -1;
            for (int i = 0; i < MesesContados; i++)
                if (melhor < 0 || res[i] > res[melhor]) melhor = i;
            Indicadores = new List<IndicadorRelatorio>
            {
                new IndicadorRelatorio($"Resultado em {Ano}", Dinheiro.ComSinal(resultado),
                    (Ano == DateTime.Today.Year ? $"até {DateTime.Today:dd/MM} · " : "") + "receitas − despesas", resultado < 0 ? "neg" : "pos"),
                new IndicadorRelatorio("Sobra média por mês", Dinheiro.ComSinal(resultado / MesesContados),
                    rec.Sum() > 0 ? $"{Dinheiro.Percentual(Math.Max(0, resultado) / rec.Sum())} das receitas guardadas" : ""),
                new IndicadorRelatorio($"Comparado a {Ano - 1}", Dinheiro.ComSinal(resultado - resultadoAnt),
                    $"em {Ano - 1} o resultado foi {Dinheiro.ComSinal(resultadoAnt)}", resultado >= resultadoAnt ? "pos" : "neg"),
                melhor < 0 || res[melhor] <= 0
                    ? new IndicadorRelatorio("Melhor mês", "—", "nenhum mês com sobra")
                    : new IndicadorRelatorio("Melhor mês", Dinheiro.NomeMes(melhor + 1), $"sobraram {Dinheiro.Formatar(res[melhor])}")
            };
            Nota = "Resultado = receitas − despesas do mês (compras no cartão contam no mês da fatura). Acumulado = soma dos resultados desde janeiro.";
        }

        // ================================================================ ações

        private void AbrirCelula(CelulaRelatorio c)
        {
            if (!c.Clicavel || Modo?.Valor == "res") return;
            Principal.AbrirLancamentos(new DateTime(Ano, c.Mes, 1), c.CategoriaId);
        }

        private void SalvarPdf()
        {
            if (SemDados)
            {
                Mensagens.Atencao("Não há dados neste relatório para gerar o PDF.");
                return;
            }
            RelatorioImpressao.AbrirPdf($"{Modo.Texto} · {Ano}", Indicadores, Meses, ColunaTotal, ColunaVs, Linhas, Nota);
        }
    }

    // ==================================================================== auxiliares

    public class IndicadorRelatorio
    {
        public IndicadorRelatorio(string titulo, string valor, string detalhe, string tom = null)
        {
            Titulo = titulo;
            Valor = valor;
            Detalhe = detalhe;
            Tom = tom;
        }

        public string Titulo { get; }
        public string Valor { get; }
        public string Detalhe { get; }
        public string Tom { get; }
    }

    public class LinhaRelatorio
    {
        public string Nome { get; set; }
        /// <summary>Cor da categoria (quadradinho). Nulo = sem quadradinho.</summary>
        public string Cor { get; set; }
        public bool TemCor => !string.IsNullOrEmpty(Cor);
        public bool EhTotal { get; set; }
        public decimal TotalValor { get; set; }
        public string Total { get; set; }
        public string TomTotal { get; set; }
        public string Vs { get; set; }
        public string TomVs { get; set; }
        public List<CelulaRelatorio> Celulas { get; set; } = new List<CelulaRelatorio>();
    }

    public class CelulaRelatorio
    {
        public string Texto { get; set; }
        public decimal Valor { get; set; }
        public int Mes { get; set; }
        public int? CategoriaId { get; set; }
        public bool Clicavel { get; set; }
        /// <summary>Cor do texto (resultado positivo/negativo).</summary>
        public string Tom { get; set; }
        /// <summary>Fundo de destaque (mês de maior valor): neg ou pos.</summary>
        public string Fundo { get; set; }
    }
}
