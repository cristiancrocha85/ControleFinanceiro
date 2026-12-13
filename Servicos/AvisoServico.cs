using ControleFinanceiro.Infra;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    public class AvisoDia
    {
        /// <summary>neg (vermelho), aviso (amarelo) ou destaque (azul).</summary>
        public string Tom { get; set; }
        public string Titulo { get; set; }
        public string Detalhe { get; set; }
        public string Acao { get; set; }
        /// <summary>Chave da tela que o botão abre.</summary>
        public string Pagina { get; set; }
    }

    /// <summary>Junta o que merece atenção hoje: contas vencidas, faturas, aplicações vencendo e metas no fim do prazo.</summary>
    public static class AvisoServico
    {
        public const string ChaveLigado = "avisos_ao_abrir";
        public const string ChaveOcultoEm = "avisos_ocultos_em";

        public static bool Ligado => ConfigRepo.LerBool(ChaveLigado, true);
        public static bool OcultoHoje => ConfigRepo.Ler(ChaveOcultoEm) == Db.Data(DateTime.Today);
        public static void OcultarHoje() => ConfigRepo.Gravar(ChaveOcultoEm, Db.Data(DateTime.Today));

        private static string Dias(int n) => n == 1 ? "1 dia" : $"{n} dias";

        private static string Nomes(IEnumerable<string> nomes)
        {
            var lista = nomes.ToList();
            string texto = string.Join(", ", lista.Take(3));
            return lista.Count > 3 ? $"{texto} e mais {lista.Count - 3}" : texto;
        }

        public static List<AvisoDia> Gerar()
        {
            DateTime hoje = DateTime.Today;
            var avisos = new List<AvisoDia>();

            // ---------------- contas a pagar
            var vencidas = ContaPagarRepo.AbertasAte(hoje.AddDays(-1));
            if (vencidas.Count > 0)
                avisos.Add(new AvisoDia
                {
                    Tom = "neg",
                    Titulo = vencidas.Count == 1 ? "1 conta vencida" : $"{vencidas.Count} contas vencidas",
                    Detalhe = Nomes(vencidas.Select(c => $"{c.Descricao} ({Dias((hoje - c.Vencimento).Days)})")) +
                              " · " + Dinheiro.Formatar(vencidas.Sum(c => c.Valor)),
                    Acao = "Pagar",
                    Pagina = "contas"
                });

            var deHoje = ContaPagarRepo.AbertasEntre(hoje, hoje);
            if (deHoje.Count > 0)
                avisos.Add(new AvisoDia
                {
                    Tom = "aviso",
                    Titulo = deHoje.Count == 1 ? "1 conta vence hoje" : $"{deHoje.Count} contas vencem hoje",
                    Detalhe = Nomes(deHoje.Select(c => c.Descricao)) + " · " + Dinheiro.Formatar(deHoje.Sum(c => c.Valor)),
                    Acao = "Ver",
                    Pagina = "contas"
                });

            var proximas = ContaPagarRepo.AbertasEntre(hoje.AddDays(1), hoje.AddDays(3));
            if (proximas.Count > 0)
                avisos.Add(new AvisoDia
                {
                    Tom = "destaque",
                    Titulo = proximas.Count == 1 ? "1 conta vence nos próximos 3 dias" : $"{proximas.Count} contas vencem nos próximos 3 dias",
                    Detalhe = Nomes(proximas.Select(c => $"{c.Descricao} ({c.Vencimento:dd/MM})")) + " · " + Dinheiro.Formatar(proximas.Sum(c => c.Valor)),
                    Acao = "Ver",
                    Pagina = "contas"
                });

            // ---------------- faturas de cartão
            foreach (var (cartao, mes, venc, total) in CartaoRepo.FaturasAPagarAte(hoje.AddDays(5)))
            {
                int dias = (venc - hoje).Days;
                avisos.Add(new AvisoDia
                {
                    Tom = dias < 0 ? "neg" : "aviso",
                    Titulo = dias < 0 ? $"Fatura {cartao.Nome} venceu há {Dias(-dias)}"
                           : dias == 0 ? $"Fatura {cartao.Nome} vence hoje"
                           : $"Fatura {cartao.Nome} vence em {Dias(dias)}",
                    Detalhe = $"{Dinheiro.Formatar(total)} · vencimento {venc:dd/MM}",
                    Acao = "Ver fatura",
                    Pagina = "cartoes"
                });
            }

            // ---------------- renda fixa vencendo
            foreach (var inv in RendaFixaRepo.Listar().Where(i => i.Vencimento.HasValue && i.Vencimento.Value >= hoje && i.Vencimento.Value <= hoje.AddDays(15)))
            {
                int dias = (inv.Vencimento.Value - hoje).Days;
                avisos.Add(new AvisoDia
                {
                    Tom = "destaque",
                    Titulo = dias == 0 ? $"{inv.Nome} vence hoje" : $"{inv.Nome} vence em {Dias(dias)}",
                    Detalhe = $"{Dinheiro.Formatar(inv.ValorAtual)} · decida se vai reaplicar",
                    Acao = "Ver",
                    Pagina = "investimentos"
                });
            }

            // ---------------- metas no último mês do prazo
            foreach (var m in MetaRepo.Listar(hoje).Where(m => !m.Concluida && m.MesesRestantes(hoje) == 1))
                avisos.Add(new AvisoDia
                {
                    Tom = "aviso",
                    Titulo = $"Meta \"{m.Nome}\" termina este mês",
                    Detalhe = $"faltam {Dinheiro.Formatar(m.Falta)} para chegar em {Dinheiro.Formatar(m.Alvo)}",
                    Acao = "Ver",
                    Pagina = "metas"
                });

            return avisos;
        }
    }
}
