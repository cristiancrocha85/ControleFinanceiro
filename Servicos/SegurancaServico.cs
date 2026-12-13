using System.Security.Cryptography;
using System.Text;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>PIN opcional para abrir o programa. Guarda só o hash (com sal), nunca o PIN.</summary>
    public static class SegurancaServico
    {
        public static bool PinAtivo => !string.IsNullOrEmpty(ConfigRepo.Ler("pin_hash", ""));

        public static void DefinirPin(string pin)
        {
            if (string.IsNullOrWhiteSpace(pin) || pin.Length < 4 || !pin.All(char.IsDigit))
                throw new InvalidOperationException("O PIN precisa ter pelo menos 4 números.");
            byte[] sal = RandomNumberGenerator.GetBytes(16);
            ConfigRepo.Gravar("pin_sal", Convert.ToBase64String(sal));
            ConfigRepo.Gravar("pin_hash", Hash(pin, sal));
        }

        public static void RemoverPin()
        {
            ConfigRepo.Gravar("pin_hash", "");
            ConfigRepo.Gravar("pin_sal", "");
        }

        public static bool Conferir(string pin)
        {
            string hash = ConfigRepo.Ler("pin_hash", "");
            string sal = ConfigRepo.Ler("pin_sal", "");
            if (string.IsNullOrEmpty(hash)) return true;
            if (string.IsNullOrEmpty(pin) || string.IsNullOrEmpty(sal)) return false;
            byte[] esperado = Convert.FromBase64String(hash);
            byte[] obtido = Convert.FromBase64String(Hash(pin, Convert.FromBase64String(sal)));
            return CryptographicOperations.FixedTimeEquals(esperado, obtido);
        }

        private static string Hash(string pin, byte[] sal)
        {
            byte[] h = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), sal, 100_000, HashAlgorithmName.SHA256, 32);
            return Convert.ToBase64String(h);
        }
    }
}
