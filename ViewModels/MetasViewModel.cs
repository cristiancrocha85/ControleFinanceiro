using System.Globalization;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>Metas de economia: quanto juntar, até quando, e quanto guardar por mês para chegar lá.</summary>
    public class MetasViewModel : PaginaBase
    {
        public MetasViewModel(MainViewModel principal) : base(principal)
        {
            Movimentos = new List<Opcao> { new Opcao("guardar", "Guardar"), new Opcao("retirar", "Retirar") };
            _movimento = Movimentos[0];
            NovaCommand = new RelayCommand(Nova);
            SalvarCommand = new RelayCommand(Salvar);
            ExcluirCommand = new RelayCommand(Excluir);
            EditarCommand = new RelayCommand(p => { if (p is CartaoMeta c) Editar(c); });
            GuardarCommand = new RelayCommand(p => { if (p is CartaoMeta c) AbrirGuardar(c); });
            ConfirmarGuardarCommand = new RelayCommand(ConfirmarGuardar);
            IrInvestimentosCommand = new RelayCommand(() => Principal.IrPara("investimentos"));
        }

        public override string Titulo => "Metas";
        public override string Subtitulo => "Objetivos para juntar dinheiro, com quanto guardar por mês";
        public override bool UsaMes => false;

        // ================================================================ indicadores
        public string TotalGuardado { get; private set; }
        public string TotalAlvo { get; private set; }
        public string PorMes { get; private set; }
        public string GuardadoMes { get; private set; }
        public string GuardadoMesTitulo { get; private set; }
        public string GuardadoMesDetalhe { get; private set; }
        public string TomGuardadoMes { get; private set; }

        public List<CartaoMeta> Metas { get; private set; } = new List<CartaoMeta>();
        public bool SemMetas => Metas.Count == 0;

        // ================================================================ formulário (nova / editar)
        private string _modo = "nova";
        /// <summary>nova, editar ou guardar.</summary>
        public string Modo
        {
            get => _modo;
            private set
            {
                Set(ref _modo, value);
                OnPropertyChanged(nameof(ModoFormulario));
                OnPropertyChanged(nameof(ModoGuardar));
                OnPropertyChanged(nameof(Editando));
                OnPropertyChanged(nameof(TituloForm));
            }
        }
        public bool ModoFormulario => Modo != "guardar";
        public bool ModoGuardar => Modo == "guardar";
        public bool Editando => Modo == "editar";
        public string TituloForm => Editando ? "Editar meta" : "Nova meta";

        private int _editandoId;
        private DateTime _criadaEm = DateTime.Today;
        private string _cor;

        private string _nome;
        public string Nome { get => _nome; set => Set(ref _nome, value); }

        private string _alvo;
        public string Alvo { get => _alvo; set { if (Set(ref _alvo, value)) AtualizarDica(); } }

        private string _prazo;
        /// <summary>Mês/ano, ex.: 12/2027. Vazio = sem prazo.</summary>
        public string Prazo { get => _prazo; set { if (Set(ref _prazo, value)) AtualizarDica(); } }

        public List<OpcaoOnde> Ondes { get; private set; } = new List<OpcaoOnde>();
        private OpcaoOnde _onde;
        public OpcaoOnde Onde { get => _onde; set { if (Set(ref _onde, value)) AtualizarDica(); } }

        public string Dica { get; private set; }

        // ================================================================ guardar dinheiro
        private CartaoMeta _metaGuardar;
        public CartaoMeta MetaGuardar { get => _metaGuardar; private set => Set(ref _metaGuardar, value); }
        public bool GuardarLigada => MetaGuardar?.Ligada == true;
        public bool GuardarManual => MetaGuardar != null && !MetaGuardar.Ligada;

        public List<Opcao> Movimentos { get; }
        private Opcao _movimento;
        public Opcao Movimento { get => _movimento; set => Set(ref _movimento, value); }

        private string _valorGuardar;
        public string ValorGuardar { get => _valorGuardar; set => Set(ref _valorGuardar, value); }

        private DateTime? _dataGuardar = DateTime.Today;
        public DateTime? DataGuardar { get => _dataGuardar; set => Set(ref _dataGuardar, value); }

        public RelayCommand NovaCommand { get; }
        public RelayCommand SalvarCommand { get; }
        public RelayCommand ExcluirCommand { get; }
        public RelayCommand EditarCommand { get; }
        public RelayCommand GuardarCommand { get; }
        public RelayCommand ConfirmarGuardarCommand { get; }
        public RelayCommand IrInvestimentosCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            DateTime hoje = DateTime.Today;
            var metas = MetaRepo.Listar(hoje);
            Metas = metas.Select(m => new CartaoMeta(m, hoje)).ToList();

            var ativas = metas.Where(m => !m.Concluida).ToList();
            decimal necessario = ativas.Sum(m => m.MensalNecessario(hoje));
            decimal noMes = metas.Sum(m => m.GuardadoNoMes);

            TotalGuardado = Dinheiro.Formatar(metas.Sum(m => m.Guardado));
            TotalAlvo = metas.Count == 0 ? "nenhuma meta criada" : $"de {Dinheiro.Formatar(metas.Sum(m => m.Alvo))} no total";
            PorMes = Dinheiro.Formatar(necessario);
            GuardadoMesTitulo = "Guardado em " + Dinheiro.NomeMes(hoje.Month).ToLower(Dinheiro.PtBr);
            GuardadoMes = Dinheiro.ComSinal(noMes);
            if (necessario > 0)
            {
                decimal frac = noMes / necessario;
                GuardadoMesDetalhe = $"{Dinheiro.Percentual(Math.Max(0, frac))} do necessário";
                TomGuardadoMes = frac >= 1 ? "pos" : "aviso";
            }
            else
            {
                GuardadoMesDetalhe = "nenhum valor necessário neste mês";
                TomGuardadoMes = null;
            }

            Ondes = new List<OpcaoOnde> { new OpcaoOnde(null, "Registrar à mão") };
            foreach (var i in RendaFixaRepo.Listar())
                Ondes.Add(new OpcaoOnde(i.Id, $"{i.Nome}{(string.IsNullOrWhiteSpace(i.Instituicao) ? "" : " (" + i.Instituicao + ")")} — acompanha o saldo sozinha",
                    i.ValorAtual));

            foreach (var n in new[] { nameof(Metas), nameof(SemMetas), nameof(TotalGuardado), nameof(TotalAlvo), nameof(PorMes),
                         nameof(GuardadoMes), nameof(GuardadoMesTitulo), nameof(GuardadoMesDetalhe), nameof(TomGuardadoMes), nameof(Ondes) })
                OnPropertyChanged(n);

            if (Modo == "guardar" && MetaGuardar != null)
            {
                var atual = Metas.FirstOrDefault(c => c.Meta.Id == MetaGuardar.Meta.Id);
                if (atual == null) Nova(); else { MetaGuardar = atual; AvisarGuardar(); }
            }
            else if (Modo == "editar" && Metas.Any(c => c.Meta.Id == _editandoId))
                Onde = Ondes.FirstOrDefault(o => o.InvestimentoId == Onde?.InvestimentoId) ?? Ondes[0];
            else Nova();
        }

        // ================================================================ nova / editar

        private void Nova()
        {
            _editandoId = 0;
            _criadaEm = DateTime.Today;
            _cor = null;
            Nome = "";
            Alvo = "";
            Prazo = "";
            Onde = Ondes.FirstOrDefault();
            MetaGuardar = null;
            AvisarGuardar();
            Modo = "nova";
            AtualizarDica();
        }

        private void Editar(CartaoMeta c)
        {
            var m = c.Meta;
            _editandoId = m.Id;
            _criadaEm = m.CriadaEm;
            _cor = m.Cor;
            Nome = m.Nome;
            Alvo = Dinheiro.Numero(m.Alvo, 2);
            Prazo = m.Prazo?.ToString("MM/yyyy", CultureInfo.InvariantCulture) ?? "";
            Onde = Ondes.FirstOrDefault(o => o.InvestimentoId == m.InvestimentoId) ?? Ondes[0];
            MetaGuardar = null;
            AvisarGuardar();
            Modo = "editar";
            AtualizarDica();
        }

        private static bool LerPrazo(string texto, out DateTime? prazo)
        {
            prazo = null;
            if (string.IsNullOrWhiteSpace(texto)) return true;
            string[] formatos = { "MM/yyyy", "M/yyyy", "MM/yy", "M/yy" };
            if (!DateTime.TryParseExact(texto.Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return false;
            prazo = new DateTime(d.Year, d.Month, 1);
            return true;
        }

        private void AtualizarDica()
        {
            Dica = null;
            if (Dinheiro.TentarLer(Alvo, out decimal alvo) && alvo > 0 && LerPrazo(Prazo, out var prazo))
            {
                decimal ja = Onde?.Saldo ?? 0m;
                if (Editando && Onde?.InvestimentoId == null)
                    ja = Metas.FirstOrDefault(c => c.Meta.Id == _editandoId)?.Meta.Guardado ?? 0m;
                var simulada = new Meta { Alvo = alvo, Prazo = prazo, Guardado = ja };
                int? meses = simulada.MesesRestantes(DateTime.Today);
                if (simulada.Concluida)
                    Dica = "Você já tem esse valor guardado.";
                else if (meses == null)
                    Dica = $"Sem prazo: faltam {Dinheiro.Formatar(simulada.Falta)}. Coloque um mês/ano em \"Até quando\" para saber quanto guardar por mês.";
                else if (meses == 0)
                    Dica = "Esse mês já passou. Escolha um prazo a partir deste mês.";
                else
                    Dica = $"Para chegar lá, guarde {Dinheiro.Formatar(simulada.MensalNecessario(DateTime.Today))} por mês " +
                           (meses == 1 ? "neste mês." : $"pelos próximos {meses} meses (contando este).");
            }
            OnPropertyChanged(nameof(Dica));
        }

        private void Salvar()
        {
            if (!Dinheiro.TentarLer(Alvo, out decimal alvo) || alvo <= 0)
            {
                Mensagens.Atencao("Informe quanto você quer juntar.");
                return;
            }
            if (!LerPrazo(Prazo, out var prazo))
            {
                Mensagens.Atencao("Escreva o prazo como mês/ano, por exemplo 12/2027. Deixe vazio se a meta não tiver prazo.");
                return;
            }
            var m = new Meta
            {
                Id = _editandoId,
                Nome = Nome,
                Alvo = alvo,
                Prazo = prazo,
                Cor = _cor ?? MetaRepo.ProximaCor(),
                InvestimentoId = Onde?.InvestimentoId,
                CriadaEm = _criadaEm
            };
            MetaRepo.Salvar(m);
            Mensagens.Aviso(_editandoId > 0 ? "Meta atualizada" : "Meta criada");
            Modo = "nova";
            Carregar();
        }

        private void Excluir()
        {
            if (_editandoId <= 0) return;
            if (!Mensagens.ConfirmarExclusao($"Excluir a meta \"{Nome}\"? O que foi registrado nela à mão também será apagado. " +
                                             "Investimentos ligados a ela não são afetados.", "Excluir meta"))
                return;
            MetaRepo.Excluir(_editandoId);
            Mensagens.Aviso("Meta excluída");
            Modo = "nova";
            Carregar();
        }

        // ================================================================ guardar dinheiro

        private void AbrirGuardar(CartaoMeta c)
        {
            MetaGuardar = c;
            ValorGuardar = c.Meta.MensalNecessario(DateTime.Today) > 0 ? Dinheiro.Numero(c.Meta.MensalNecessario(DateTime.Today), 2) : "";
            DataGuardar = DateTime.Today;
            Movimento = Movimentos[0];
            AvisarGuardar();
            Modo = "guardar";
        }

        private void AvisarGuardar()
        {
            OnPropertyChanged(nameof(GuardarLigada));
            OnPropertyChanged(nameof(GuardarManual));
        }

        private void ConfirmarGuardar()
        {
            if (MetaGuardar == null || MetaGuardar.Ligada) return;
            if (!Dinheiro.TentarLer(ValorGuardar, out decimal valor) || valor <= 0)
            {
                Mensagens.Atencao("Informe o valor.");
                return;
            }
            bool retirar = Movimento?.Valor == "retirar";
            if (retirar && valor > MetaGuardar.Meta.Guardado)
            {
                Mensagens.Atencao($"A meta tem só {Dinheiro.Formatar(MetaGuardar.Meta.Guardado)} guardados.");
                return;
            }
            MetaRepo.Movimentar(MetaGuardar.Meta.Id, retirar ? -valor : valor, DataGuardar ?? DateTime.Today);
            Mensagens.Aviso(retirar ? "Valor retirado da meta" : "Valor guardado na meta");
            ValorGuardar = "";
            Carregar();
        }
    }

    // ==================================================================== auxiliares

    public class OpcaoOnde
    {
        public OpcaoOnde(int? investimentoId, string texto, decimal saldo = 0m)
        {
            InvestimentoId = investimentoId;
            Texto = texto;
            Saldo = saldo;
        }

        public int? InvestimentoId { get; }
        public string Texto { get; }
        public decimal Saldo { get; }
        public override string ToString() => Texto;
    }

    /// <summary>Uma meta pronta para exibir no cartão.</summary>
    public class CartaoMeta
    {
        public CartaoMeta(Meta m, DateTime hoje)
        {
            Meta = m;
            Nome = m.Nome;
            Cor = m.Cor;
            Ligada = m.InvestimentoId.HasValue;
            Onde = Ligada ? m.InvestimentoNome : "registrada à mão";
            Guardado = Dinheiro.Formatar(m.Guardado);
            AlvoTexto = "de " + Dinheiro.Formatar(m.Alvo);
            Percentual = m.Alvo > 0 ? (double)Math.Min(100m, m.Guardado / m.Alvo * 100m) : 0;
            string pct = Dinheiro.Percentual(m.Alvo > 0 ? Math.Min(1m, m.Guardado / m.Alvo) : 0m);

            int? meses = m.MesesRestantes(hoje);
            if (m.Concluida)
            {
                Status = "Concluída"; Tom = "pos";
                Rodape = $"{pct} · concluída"; Mensal = "meta alcançada";
            }
            else if (meses == null)
            {
                Status = "Sem prazo"; Tom = "suave";
                Rodape = $"{pct} · sem prazo"; Mensal = "faltam " + Dinheiro.Formatar(m.Falta);
            }
            else if (meses == 0)
            {
                Status = "Prazo vencido"; Tom = "neg";
                Rodape = $"{pct} · prazo {m.Prazo:MM/yyyy}"; Mensal = "faltam " + Dinheiro.Formatar(m.Falta);
            }
            else
            {
                // Compara com onde a meta "deveria estar" se guardasse o mesmo valor todo mês desde a criação
                var inicio = new DateTime(m.CriadaEm.Year, m.CriadaEm.Month, 1);
                int total = Math.Max(1, (m.Prazo.Value.Year - inicio.Year) * 12 + m.Prazo.Value.Month - inicio.Month + 1);
                int passados = Math.Max(0, (hoje.Year - inicio.Year) * 12 + hoje.Month - inicio.Month);
                decimal ideal = m.Alvo * passados / total;
                if (m.Guardado >= ideal) { Status = "No ritmo"; Tom = "pos"; }
                else if (m.Guardado >= ideal * 0.8m) { Status = "Apertado"; Tom = "aviso"; }
                else { Status = "Atrasada"; Tom = "neg"; }

                decimal mensal = m.MensalNecessario(hoje);
                Rodape = $"{pct} · prazo {m.Prazo:MM/yyyy}";
                Mensal = meses == 1 ? Dinheiro.Formatar(mensal) + " este mês" : Dinheiro.Formatar(mensal) + "/mês";
            }
        }

        public Meta Meta { get; }
        public string Nome { get; }
        public string Cor { get; }
        public bool Ligada { get; }
        public string Onde { get; }
        public string Guardado { get; }
        public string AlvoTexto { get; }
        /// <summary>De 0 a 100.</summary>
        public double Percentual { get; }
        public string Status { get; }
        public string Tom { get; }
        public string Rodape { get; }
        public string Mensal { get; }
    }
}
