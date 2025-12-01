// Services/RuntimeHistorianConnectionProvider.cs
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Controlmes_Agro.Services
{
    public sealed class RuntimeHistorianConnectionProvider : IHistorianConnectionProvider
    {
        private readonly object _lock = new();
        private string? _current;
        private readonly string _persistPath;

        public RuntimeHistorianConnectionProvider(IConfiguration cfg, IHostEnvironment env)
        {
            var appData = Path.Combine(env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(appData);
            _persistPath = Path.Combine(appData, "HistorianConnection.json");

            // 1) arquivo persistido
            if (File.Exists(_persistPath))
            {
                try
                {
                    var json = File.ReadAllText(_persistPath);
                    var model = JsonSerializer.Deserialize<PersistModel>(json);
                    if (!string.IsNullOrWhiteSpace(model?.ConnectionString))
                    {
                        _current = model!.ConnectionString;
                        return;
                    }
                }
                catch { /* ignore */ }
            }

            // 2) appsettings:HistorianConnection
            var cs = cfg.GetConnectionString("HistorianConnection");
            if (!string.IsNullOrWhiteSpace(cs))
            {
                _current = cs;
                return;
            }

            // 3) appsettings:DefaultConnection
            cs = cfg.GetConnectionString("DefaultConnection");
            if (!string.IsNullOrWhiteSpace(cs))
            {
                _current = cs;
            }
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
            // testa abrindo/fechando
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

            lock (_lock) _current = connectionString;

            if (persist)
            {
                try
                {
                    var json = JsonSerializer.Serialize(new PersistModel { ConnectionString = connectionString }, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(_persistPath, json);
                }
                catch (System.Exception ex)
                {
                    // conexão aplicada, mas não persistiu
                    return (true, $"Conexão aplicada, mas falhou ao persistir: {ex.Message}");
                }
            }

            return (true, null);
        }

        private sealed class PersistModel
        {
            public string? ConnectionString { get; set; }
        }
    }
}
