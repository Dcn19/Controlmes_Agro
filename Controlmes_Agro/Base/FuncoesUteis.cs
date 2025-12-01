// Base/FuncoesUteis.cs
using System.Security.Cryptography;
using System.Text;

namespace Controlmes_Agro.Base
{
    public static class FuncoesUteis
    {
        // MD5 em hex minúsculo (compatível com seu legado)
        public static string CalculateMD5Hash(string input)
        {
            using var md5 = MD5.Create();
            var bytes = Encoding.UTF8.GetBytes(input);
            var hash = md5.ComputeHash(bytes);
            var sb = new StringBuilder();
            foreach (var b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }
}

