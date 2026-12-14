using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Threading;
using Microsoft.Win32;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Skin do Rainmeter na área de trabalho: saldo total, saldo por conta, faturas e próximos vencimentos.
    ///
    /// O programa escreve a skin inteira (Skins\ControleFinanceiro\Resumo.ini) com os valores e o visual
    /// escolhido em Configurações, e manda o Rainmeter recarregar. Com o programa fechado, a skin continua
    /// mostrando os últimos valores. A engrenagem da skin abre as Configurações do programa.
    ///
    /// As escolhas ficam em PreferenciasLocais (são deste computador). Teste e Oficial têm skins separadas.
    /// </summary>
    public static class SkinServico
    {
        // ---------------------------------------------------------------- preferências

        public static bool Ativa
        {
            get => PreferenciasLocais.Ler("SkinAtiva", "0") == "1";
            private set => PreferenciasLocais.Gravar("SkinAtiva", value ? "1" : "0");
        }

        public static int Escala { get => LerInt("SkinEscala", 100, 70, 160); set => PreferenciasLocais.Gravar("SkinEscala", value.ToString()); }
        public static int Opacidade { get => LerInt("SkinOpacidade", 88, 30, 100); set => PreferenciasLocais.Gravar("SkinOpacidade", value.ToString()); }
        public static string TemaSkin { get => PreferenciasLocais.Ler("SkinTema", "escuro"); set => PreferenciasLocais.Gravar("SkinTema", value); }
        public static string Cor { get => PreferenciasLocais.Ler("SkinCor", "verde"); set => PreferenciasLocais.Gravar("SkinCor", value); }
        public static bool MostrarContas { get => LerBool("SkinContas", true); set => GravarBool("SkinContas", value); }
        public static bool MostrarCartoes { get => LerBool("SkinCartoes", true); set => GravarBool("SkinCartoes", value); }
        public static bool MostrarVencimentos { get => LerBool("SkinVencimentos", true); set => GravarBool("SkinVencimentos", value); }
        public static bool OcultarValores { get => LerBool("SkinOcultar", false); set => GravarBool("SkinOcultar", value); }

        private static int LerInt(string chave, int padrao, int min, int max) =>
            int.TryParse(PreferenciasLocais.Ler(chave, padrao.ToString()), out int v) ? Math.Clamp(v, min, max) : padrao;
        private static bool LerBool(string chave, bool padrao) => PreferenciasLocais.Ler(chave, padrao ? "1" : "0") == "1";
        private static void GravarBool(string chave, bool v) => PreferenciasLocais.Gravar(chave, v ? "1" : "0");

        public static readonly (string Valor, string Texto)[] Cores =
        {
            ("verde", "Verde"), ("azul", "Azul"), ("amarelo", "Amarelo"), ("roxo", "Roxo"), ("rosa", "Rosa")
        };

        // ---------------------------------------------------------------- Rainmeter

        /// <summary>Nome da pasta da skin dentro de Skins (Teste e Oficial separados).</summary>
        public static string NomeConfig => Ambiente.EhTeste ? "ControleFinanceiroTeste" : "ControleFinanceiro";
        private const string ArquivoSkin = "Resumo.ini";

        /// <summary>Caminho do Rainmeter.exe, ou nulo se não estiver instalado.</summary>
        public static string ExeRainmeter
        {
            get
            {
                try
                {
                    foreach (var p in Process.GetProcessesByName("Rainmeter"))
                    {
                        try
                        {
                            string f = p.MainModule?.FileName;
                            if (!string.IsNullOrEmpty(f) && File.Exists(f)) return f;
                        }
                        catch { }
                    }
                }
                catch { }

                var candidatos = new List<string>();
                foreach (var (raiz, sub) in new[]
                         {
                             (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Rainmeter"), (Registry.LocalMachine, @"SOFTWARE\Rainmeter"),
                             (Registry.CurrentUser, @"Software\Rainmeter")
                         })
                {
                    try
                    {
                        using var k = raiz.OpenSubKey(sub);
                        if (k?.GetValue("") is string pasta && pasta.Length > 0) candidatos.Add(Path.Combine(pasta, "Rainmeter.exe"));
                    }
                    catch { }
                }
                candidatos.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Rainmeter", "Rainmeter.exe"));
                candidatos.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Rainmeter", "Rainmeter.exe"));
                foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
                    candidatos.Add(Path.Combine(d.RootDirectory.FullName, "Rainmeter", "Rainmeter.exe"));
                return candidatos.FirstOrDefault(File.Exists);
            }
        }

        /// <summary>Pasta Skins do Rainmeter (lê o SkinPath do Rainmeter.ini; padrão: Documentos\Rainmeter\Skins).</summary>
        public static string PastaSkins
        {
            get
            {
                string exe = ExeRainmeter;
                var inis = new List<string>();
                if (exe != null) inis.Add(Path.Combine(Path.GetDirectoryName(exe), "Rainmeter.ini")); // instalação portátil
                inis.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rainmeter", "Rainmeter.ini"));
                foreach (string ini in inis.Where(File.Exists))
                {
                    try
                    {
                        foreach (string linha in File.ReadAllLines(ini))
                        {
                            var t = linha.Trim();
                            if (t.StartsWith("SkinPath=", StringComparison.OrdinalIgnoreCase))
                            {
                                string p = Environment.ExpandEnvironmentVariables(t.Substring(9).Trim());
                                if (p.Length > 0) return p;
                            }
                        }
                    }
                    catch { }
                }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rainmeter", "Skins");
            }
        }

        private static string PastaDaSkin => Path.Combine(PastaSkins, NomeConfig);

        private static void Comando(string argumentos)
        {
            string exe = ExeRainmeter ?? throw new InvalidOperationException("Rainmeter não encontrado neste computador.");
            Process.Start(new ProcessStartInfo(exe, argumentos) { UseShellExecute = false, CreateNoWindow = true });
        }

        // ---------------------------------------------------------------- ligar / desligar

        public static void Ligar()
        {
            if (ExeRainmeter == null)
                throw new InvalidOperationException("O Rainmeter não está instalado neste computador. Baixe em rainmeter.net, instale e tente de novo.");
            bool nova = !File.Exists(Path.Combine(PastaDaSkin, ArquivoSkin));
            Gravar();
            Ativa = true;
            if (nova)
            {
                Comando("!RefreshApp");          // o Rainmeter só enxerga skins novas depois de recarregar a lista
                Thread.Sleep(1500);
            }
            Comando($"!ActivateConfig \"{NomeConfig}\" \"{ArquivoSkin}\"");
            Iniciar();
        }

        public static void Desligar()
        {
            Ativa = false;
            Parar();
            try { if (ExeRainmeter != null) Comando($"!DeactivateConfig \"{NomeConfig}\""); } catch { }
        }

        // ---------------------------------------------------------------- atualização automática

        private static DispatcherTimer _espera, _relogio;

        /// <summary>Com a skin ligada: atualiza agora, quando algo muda no banco (alguns segundos depois) e a cada 30 min.</summary>
        public static void Iniciar()
        {
            Parar();
            if (!Ativa) return;
            _espera ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _espera.Tick -= AoEsperar;
            _espera.Tick += AoEsperar;
            _relogio ??= new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            _relogio.Tick -= AoEsperar;
            _relogio.Tick += AoEsperar;
            _relogio.Start();
            Db.AoAlterar -= AoAlterarBanco;
            Db.AoAlterar += AoAlterarBanco;
            AtualizarEmSegundoPlano();
        }

        public static void Parar()
        {
            Db.AoAlterar -= AoAlterarBanco;
            _espera?.Stop();
            _relogio?.Stop();
        }

        /// <summary>Atualiza logo (usado ao mexer nas opções de Configurações).</summary>
        public static void AgendarAtualizacao()
        {
            if (!Ativa) return;
            if (_espera == null) { AtualizarEmSegundoPlano(); return; }
            _espera.Interval = TimeSpan.FromMilliseconds(400);
            _espera.Stop();
            _espera.Start();
        }

        private static void AoAlterarBanco() =>
            System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                if (_espera == null) return;
                _espera.Interval = TimeSpan.FromSeconds(3);
                _espera.Stop();
                _espera.Start();
            });

        private static void AoEsperar(object sender, EventArgs e)
        {
            _espera?.Stop();
            AtualizarEmSegundoPlano();
        }

        private static int _rodando;

        private static void AtualizarEmSegundoPlano()
        {
            if (Interlocked.Exchange(ref _rodando, 1) == 1) return;
            Task.Run(() =>
            {
                try { AtualizarAgora(); }
                catch { /* Rainmeter fechado ou pasta indisponível: tenta na próxima */ }
                finally { Interlocked.Exchange(ref _rodando, 0); }
            });
        }

        /// <summary>Regrava a skin e manda o Rainmeter recarregar (se estiver aberto).</summary>
        public static void AtualizarAgora()
        {
            if (!Ativa) return;
            Gravar();
            if (Process.GetProcessesByName("Rainmeter").Length > 0) Comando($"!Refresh \"{NomeConfig}\"");
        }

        // ---------------------------------------------------------------- dados

        private class Dados
        {
            public decimal SaldoTotal;
            public List<(string Nome, decimal Saldo)> Contas = new();
            public List<(string Nome, DateTime Vencimento, decimal Fatura, decimal Usado, decimal Limite)> Cartoes = new();
            public List<(string Descricao, DateTime Vencimento, decimal Valor)> Vencimentos = new();
        }

        private static Dados Ler()
        {
            var d = new Dados();
            var saldos = ContaBancariaRepo.Saldos();
            foreach (var c in ContaBancariaRepo.Listar())
            {
                decimal s = saldos.TryGetValue(c.Id, out var v) ? v : c.SaldoInicial;
                d.Contas.Add((c.Nome, s));
                d.SaldoTotal += s;
            }
            foreach (var c in CartaoRepo.Listar())
            {
                string mes = CartaoRepo.FaturaAtual(c);
                var totais = CartaoRepo.TotaisPorFatura(c.Id);
                d.Cartoes.Add((c.Nome, CartaoRepo.Vencimento(c, mes), totais.TryGetValue(mes, out var t) ? t : 0m,
                    CartaoRepo.LimiteUsado(c.Id), c.Limite));
            }
            foreach (var cp in ContaPagarRepo.AbertasAte(DateTime.Today.AddDays(15)).OrderBy(x => x.Vencimento).Take(5))
                d.Vencimentos.Add((cp.Descricao, cp.Vencimento, cp.Valor));
            return d;
        }

        // ---------------------------------------------------------------- desenho da skin

        private static string Rgb((int R, int G, int B) c, int a = 255) => $"{c.R},{c.G},{c.B},{a}";

        private static (int, int, int) CorDestaque(bool claro) => Cor switch
        {
            "azul" => claro ? (24, 95, 165) : (85, 160, 235),
            "amarelo" => claro ? (133, 79, 11) : (242, 181, 58),
            "roxo" => claro ? (83, 74, 183) : (160, 152, 236),
            "rosa" => claro ? (153, 53, 86) : (237, 147, 177),
            _ => claro ? (15, 110, 86) : (93, 202, 165)
        };

        private static string Texto(string s, int max = 26)
        {
            s = (s ?? "").Replace("#", "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > max ? s.Substring(0, max - 1) + "…" : s;
        }

        private static string Quando(DateTime venc)
        {
            int dias = (venc.Date - DateTime.Today).Days;
            return dias < 0 ? $"venceu {venc:dd/MM}" : dias == 0 ? "hoje" : dias == 1 ? "amanhã" : venc.ToString("dd/MM");
        }

        /// <summary>Monta o Resumo.ini da skin (UTF-16 com BOM, como o Rainmeter pede para acentos).</summary>
        public static void Gravar()
        {
            var d = Ler();
            bool claro = TemaSkin == "claro";
            double s = Escala / 100.0;
            int A(double v) => (int)Math.Round(v * s);
            int alfa = (int)Math.Round(Opacidade * 2.55);
            bool ocultar = OcultarValores;
            string Din(decimal v) => ocultar ? "R$ •••••" : Dinheiro.Formatar(v);

            var fundo = claro ? (248, 249, 251) : (18, 22, 30);
            var texto = claro ? (28, 32, 40) : (232, 236, 242);
            var suave = claro ? (70, 78, 90) : (184, 192, 204);
            var fraco = claro ? (110, 118, 130) : (139, 149, 165);
            var linhaSep = claro ? "0,0,0,22" : "255,255,255,22";
            var destaque = CorDestaque(claro);
            var negativo = claro ? (163, 45, 45) : (240, 120, 110);
            var fatura = claro ? (153, 60, 29) : (240, 153, 123);
            var amarelo = (239, 159, 39);

            const int L = 290;   // largura base
            const int P = 18;    // margem
            string exe = Environment.ProcessPath ?? "";
            var sb = new StringBuilder();
            var meters = new StringBuilder();
            int n = 0;
            int y = 16;

            void Str(int x, int yy, string txt, int tam, (int, int, int) cor, bool direita = false, bool negrito = false, int largura = 0, string extra = null)
            {
                n++;
                meters.AppendLine($"[T{n}]");
                meters.AppendLine("Meter=String");
                meters.AppendLine($"X={A(x)}");
                meters.AppendLine($"Y={A(yy)}");
                if (largura > 0) { meters.AppendLine($"W={A(largura)}"); meters.AppendLine("ClipString=1"); }
                meters.AppendLine("FontFace=Segoe UI");
                meters.AppendLine($"FontSize={Math.Max(6, A(tam))}");
                if (negrito) meters.AppendLine("FontWeight=600");
                meters.AppendLine($"FontColor={Rgb(cor)}");
                if (direita) meters.AppendLine("StringAlign=Right");
                meters.AppendLine("AntiAlias=1");
                if (extra != null) meters.AppendLine(extra);
                meters.AppendLine($"Text={txt}");
                meters.AppendLine();
            }

            void Forma(string forma)
            {
                n++;
                meters.AppendLine($"[F{n}]");
                meters.AppendLine("Meter=Shape");
                meters.AppendLine($"Shape={forma}");
                meters.AppendLine();
            }

            void Separador()
            {
                y += 6;
                Forma($"Rectangle {A(P)},{A(y)},{A(L - 2 * P)},1 | Fill Color {linhaSep} | StrokeWidth 0");
                y += 10;
            }

            // Cabeçalho: marca, título e engrenagem
            Forma($"Rectangle {A(P)},{A(y)},{A(22)},{A(22)},{A(6)} | Fill Color {Rgb(destaque)} | StrokeWidth 0");
            Str(P + 11, y + 2, "$", 10, claro ? (255, 255, 255) : fundo, negrito: true, extra: "StringAlign=Center");
            Str(P + 30, y + 2, Ambiente.EhTeste ? "Controle Financeiro · Teste" : "Controle Financeiro", 10, texto, negrito: true);
            n++;
            meters.AppendLine($"[Engrenagem]");
            meters.AppendLine("Meter=String");
            meters.AppendLine($"X={A(L - P)}");
            meters.AppendLine($"Y={A(y + 1)}");
            meters.AppendLine("FontFace=Segoe MDL2 Assets");
            meters.AppendLine($"FontSize={A(11)}");
            meters.AppendLine($"FontColor={Rgb(fraco)}");
            meters.AppendLine("StringAlign=Right");
            meters.AppendLine("AntiAlias=1");
            meters.AppendLine("SolidColor=0,0,0,1");
            meters.AppendLine("Text=");
            meters.AppendLine("ToolTipText=Configurar a skin");
            meters.AppendLine($"MouseOverAction=[!SetOption Engrenagem FontColor {Rgb(destaque)}][!UpdateMeter Engrenagem][!Redraw]");
            meters.AppendLine($"MouseLeaveAction=[!SetOption Engrenagem FontColor {Rgb(fraco)}][!UpdateMeter Engrenagem][!Redraw]");
            meters.AppendLine($"LeftMouseUpAction=[\"{exe}\" --skin]");
            meters.AppendLine();
            y += 34;

            // Saldo total
            Str(P, y, "Saldo total", 8, fraco);
            y += 15;
            Str(P, y, Din(d.SaldoTotal), 18, d.SaldoTotal < 0 ? negativo : destaque, negrito: true);
            y += 34;

            if (MostrarContas && d.Contas.Count > 0)
            {
                Separador();
                foreach (var c in d.Contas)
                {
                    Str(P, y, Texto(c.Nome), 9, suave, largura: 150);
                    Str(L - P, y, Din(c.Saldo), 9, c.Saldo < 0 ? negativo : texto, direita: true);
                    y += 19;
                }
            }

            if (MostrarCartoes && d.Cartoes.Count > 0)
            {
                Separador();
                Str(P, y, "Faturas", 8, fraco);
                y += 17;
                foreach (var c in d.Cartoes)
                {
                    Str(P, y, $"{Texto(c.Nome, 16)} · vence {c.Vencimento:dd/MM}", 9, suave, largura: 160);
                    Str(L - P, y, Din(c.Fatura), 9, fatura, direita: true);
                    y += 21;
                    if (c.Limite > 0)
                    {
                        double pct = Math.Clamp((double)(c.Usado / c.Limite), 0, 1);
                        int larg = L - 2 * P;
                        Forma($"Rectangle {A(P)},{A(y)},{A(larg)},{Math.Max(2, A(4))},{A(2)} | Fill Color {linhaSep} | StrokeWidth 0");
                        if (pct > 0)
                            Forma($"Rectangle {A(P)},{A(y)},{Math.Max(1, A(larg * pct))},{Math.Max(2, A(4))},{A(2)} | Fill Color {Rgb(fatura)} | StrokeWidth 0");
                        y += 7;
                        Str(L - P, y, $"{Math.Round(pct * 100)}% do limite", 7, fraco, direita: true);
                        y += 16;
                    }
                }
            }

            if (MostrarVencimentos)
            {
                Separador();
                Str(P, y, "Próximos vencimentos", 8, fraco);
                y += 17;
                if (d.Vencimentos.Count == 0)
                {
                    Str(P, y, "Nenhuma conta nos próximos 15 dias", 9, suave);
                    y += 19;
                }
                foreach (var v in d.Vencimentos)
                {
                    int dias = (v.Vencimento.Date - DateTime.Today).Days;
                    var ponto = dias <= 0 ? negativo : dias <= 3 ? amarelo : destaque;
                    Forma($"Ellipse {A(P + 3.5)},{A(y + 8)},{A(3.5)} | Fill Color {Rgb(ponto)} | StrokeWidth 0");
                    Str(P + 13, y, $"{Texto(v.Descricao, 18)} · {Quando(v.Vencimento)}", 9, texto, largura: 165);
                    Str(L - P, y, v.Valor > 0 ? Din(v.Valor) : "a definir", 9, v.Valor > 0 ? texto : fraco, direita: true);
                    y += 19;
                }
            }

            y += 8;
            string quando = DateTime.Now.ToString("dd/MM 'às' HH:mm", new CultureInfo("pt-BR"));
            Str(L / 2, y, $"Atualizado {quando} · duplo clique abre o programa", 7, fraco, extra: "StringAlign=Center");
            y += 22;

            // Cabeçalho do arquivo + fundo (o fundo vem antes dos textos para ficar por baixo)
            sb.AppendLine("; Gerado pelo Controle Financeiro. Não edite: o programa reescreve este arquivo.");
            sb.AppendLine("; Para mudar tamanho, transparência e cores: Configurações do programa (ou a engrenagem da skin).");
            sb.AppendLine("[Rainmeter]");
            sb.AppendLine("Update=-1");
            sb.AppendLine("AccurateText=1");
            sb.AppendLine($"LeftMouseDoubleClickAction=[\"{exe}\"]");
            sb.AppendLine();
            sb.AppendLine("[Metadata]");
            sb.AppendLine("Name=Controle Financeiro");
            sb.AppendLine("Information=Saldos, faturas e vencimentos do Controle Financeiro.");
            sb.AppendLine();
            sb.AppendLine("[Fundo]");
            sb.AppendLine("Meter=Shape");
            sb.AppendLine($"Shape=Rectangle 0.5,0.5,{A(L)},{A(y)},{A(14)} | Fill Color {Rgb(fundo, alfa)} | StrokeWidth 1 | Stroke Color {linhaSep}");
            sb.AppendLine();
            sb.Append(meters);

            Directory.CreateDirectory(PastaDaSkin);
            string destino = Path.Combine(PastaDaSkin, ArquivoSkin);
            string tmp = destino + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.Unicode);
            File.Move(tmp, destino, overwrite: true);
        }
    }
}
