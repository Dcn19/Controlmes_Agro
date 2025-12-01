// Services/IHistorianConnectionProvider.cs
using System.Threading;
using System.Threading.Tasks;

namespace Controlmes_Agro.Services
{
    public interface IHistorianConnectionProvider
    {
        /// Retorna a connection string atual (pode ser nula se não configurada).
        string? GetCurrentHistorianConnectionString();

        /// Retorna a connection string atual redigida (sem senha) para exibição.
        string? GetRedacted();

        /// Aplica e testa a connection string.
        /// Se persist=true e a implementação suportar, persiste em armazenamento local.
        Task<(bool ok, string? error)> TrySetAndTestAsync(string connectionString, bool persist, CancellationToken ct);
    }
}
