using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace ControleFinanceiro.Infra
{
    /// <summary>Base para ViewModels: avisa a tela quando uma propriedade muda.</summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string nome = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nome));

        protected bool Set<T>(ref T campo, T valor, [CallerMemberName] string nome = null)
        {
            if (EqualityComparer<T>.Default.Equals(campo, valor)) return false;
            campo = valor;
            OnPropertyChanged(nome);
            return true;
        }
    }

    /// <summary>Comando simples para botões.</summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object> _executar;
        private readonly Func<object, bool> _pode;

        public RelayCommand(Action executar, Func<bool> pode = null)
            : this(new Action<object>(_ => executar()), pode == null ? (Func<object, bool>)null : new Func<object, bool>(_ => pode())) { }

        public RelayCommand(Action<object> executar, Func<object, bool> pode = null)
        {
            _executar = executar;
            _pode = pode;
        }

        public event EventHandler CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object parameter) => _pode == null || _pode(parameter);

        public void Execute(object parameter)
        {
            try
            {
                _executar(parameter);
            }
            catch (Exception ex)
            {
                Mensagens.Erro(ex);
            }
        }
    }

    /// <summary>Comando assíncrono (ex.: buscar cotação na internet) que se desativa enquanto roda.</summary>
    public sealed class AsyncCommand : ICommand
    {
        private readonly Func<Task> _executar;
        private bool _rodando;

        public AsyncCommand(Func<Task> executar) => _executar = executar;

        public event EventHandler CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object parameter) => !_rodando;

        public async void Execute(object parameter)
        {
            _rodando = true;
            CommandManager.InvalidateRequerySuggested();
            try
            {
                await _executar();
            }
            catch (Exception ex)
            {
                Mensagens.Erro(ex);
            }
            finally
            {
                _rodando = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Item genérico para listas de opções (combos, abas, filtros).</summary>
    public class Opcao : ObservableObject
    {
        private bool _selecionada;

        public Opcao(string valor, string texto)
        {
            Valor = valor;
            Texto = texto;
        }

        public string Valor { get; }
        public string Texto { get; }

        public bool Selecionada
        {
            get => _selecionada;
            set => Set(ref _selecionada, value);
        }

        public override string ToString() => Texto;
    }
}
