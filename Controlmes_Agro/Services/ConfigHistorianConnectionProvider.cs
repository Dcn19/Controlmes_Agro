// Services/ConfigHistorianConnectionProvider.cs
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Controlmes_Agro.Services
{
    /// Provider simples, seed apenas do appsettings. Não persiste.
    public sealed class ConfigHistorianConnectionProvider : IHistorianConnectionProvider
    {
        private readonly object _lock = new();
        private string? _current;

        public ConfigHistorianConnectionProvider(IConfiguration cfg, string preferredKey = "HistorianConnection", string fallbackKey = "DefaultConnection")
        {
            var cs = cfg.GetConnectionString(preferredKey);
            if (string.IsNullOrWhiteSpace(cs))
                cs = cfg.GetConnectionString(fallbackKey);

            _current = cs;
        }

        public string? GetCurrentHistorianConnectionString()
        {
            lock (_lock) return _current;
        }

        public string? GetRedacted()
        {
            var raw = GetCurrentHistorianConnectionString();
            if (string.IsNullOrWhiteSpace(raw)) return null;

            try
            {
                var b = new NpgsqlConnectionStringBuilder(raw);
                if (!string.IsNullOrEmpty(b.Password)) b.Password = "******";
                return b.ToString();
            }
            catch
            {
                return raw.Replace("Password=", "Password=******");
            }
        }

        public async Task<(bool ok, string? error)> TrySetAndTestAsync(string connectionString, bool persist, CancellationToken ct)
        {
            // Testa
            try
            {
                await using (var conn = new NpgsqlConnection(connectionString))
                {
                    await conn.OpenAsync(ct);
                    await using var cmd = new NpgsqlCommand("SELECT 1;", conn);
                    _ = await cmd.ExecuteScalarAsync(ct);
                }
            }
            catch (System.Exception ex)
            {
                return (false, ex.Message);
            }

            // Atualiza em memória (não persiste em arquivo)
            lock (_lock) _current = connectionString;

            // Ignora "persist" (não suportado aqui) sem erro:
            return (true, null);
        }
    }
}
