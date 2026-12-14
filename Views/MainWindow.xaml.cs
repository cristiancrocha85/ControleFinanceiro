using System.ComponentModel;
using System.Windows;
using ControleFinanceiro.Infra;
using ControleFinanceiro.ViewModels;

namespace ControleFinanceiro.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            var vm = new MainViewModel();
            DataContext = vm;

            // Ao trocar de tela, volta a rolagem para o topo
            vm.PropertyChanged += (object _, PropertyChangedEventArgs e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.PaginaAtual))
                    Rolagem.ScrollToTop();
            };

            SourceInitialized += (_, __) => Tema.AjustarBarraDeTitulo(this);

            // Avisos do dia (contas vencendo, faturas...) logo depois que a janela aparece
            ContentRendered += (_, __) =>
            {
                try
                {
                    string pagina = AvisosWindow.MostrarSeHouver(this);
                    if (!string.IsNullOrEmpty(pagina)) vm.IrPara(pagina);
                }
                catch (Exception ex)
                {
                    Mensagens.Erro(ex);
                }
                _ = AtualizarAoAbrirAsync(vm);
            };
        }

        /// <summary>
        /// Em segundo plano, ao abrir: rendimento da renda fixa (uma vez por dia), app do celular e atualização do programa.
        /// Erros aqui não interrompem o uso: o programa tenta de novo na próxima vez.
        /// </summary>
        private static async Task AtualizarAoAbrirAsync(MainViewModel vm)
        {
            bool mudou = false;
            try
            {
                if (!Servicos.RendimentoServico.AtualizadoHoje && await Servicos.RendimentoServico.AtualizarAsync() != null) mudou = true;
            }
            catch { /* sem internet ou Banco Central fora do ar */ }
            try
            {
                // Contas fixas: virou o mês, cria as do mês (zeradas) e avisa
                var fixas = Repositorios.ContaPagarRepo.CriarFixasDoMes();
                if (fixas.Count > 0)
                {
                    mudou = true;
                    var meses = fixas.Select(f => f.Vencimento.ToString("MMMM", Dinheiro.PtBr)).Distinct().ToList();
                    string lista = string.Join("\n", fixas.Select(f => $"•  {f.Descricao} — vence {f.Vencimento:dd/MM}"));
                    Mensagens.Atencao($"Virou o mês! Criei as contas fixas de {string.Join(", ", meses)} com o valor zerado:\n\n{lista}\n\n" +
                                      "Quando a fatura chegar, coloque o valor em Contas a pagar (ou na hora de pagar).", "Contas fixas do mês");
                }
            }
            catch { }

            try
            {
                // App do celular: importa os lançamentos da pasta na nuvem e grava o resumo.json
                if (Servicos.AppCelularServico.Ligado)
                {
                    var r = await Servicos.AppCelularServico.SincronizarAsync();
                    if (r.Importados + r.Corrigidos > 0)
                    {
                        mudou = true;
                        Mensagens.Aviso(r.Importados + r.Corrigidos == 1 ? "1 lançamento do app do celular" : $"{r.Importados + r.Corrigidos} lançamentos do app do celular");
                    }
                    if (r.Erros > 0) Mensagens.Aviso($"App do celular: {r.Erros} com erro (veja em Configurações)");
                }
            }
            catch { /* pasta da nuvem indisponível: tenta na próxima */ }
            if (mudou) vm.Recarregar();

            // Daqui em diante, o que chegar do celular entra sozinho (vigia a pasta enquanto o programa está aberto)
            Servicos.MonitorCelular.AoImportar = r =>
            {
                int n = r.Importados + r.Corrigidos;
                if (n > 0)
                {
                    Mensagens.Aviso(n == 1 ? "Chegou 1 lançamento do celular" : $"Chegaram {n} lançamentos do celular");
                    vm.RecarregarSeSeguro();
                }
                if (r.Erros > 0) Mensagens.Aviso($"App do celular: {r.Erros} com erro (veja em Configurações)");
            };
            Servicos.MonitorCelular.Iniciar();

            // Skin do Rainmeter na área de trabalho (se estiver ligada neste computador)
            try { Servicos.SkinServico.Iniciar(); } catch { }

            // Atualização pelo GitHub (só na versão Oficial)
            await vm.VerificarAtualizacaoAsync(silencioso: true);
        }
    }
}
