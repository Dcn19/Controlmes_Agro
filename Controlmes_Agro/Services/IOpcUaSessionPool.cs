// Services/IOpcUaSessionPool.cs
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua.Client;

namespace Controlmes_Agro.OpcUa
{
    public enum SessionState
    {
        Stopped = 0,
        Disconnected = 1,
        Connecting = 2,
        Connected = 3,
        Faulted = 4
    }

    public sealed class SessionSnapshot
    {
        public string Id { get; init; } = "";      // ApplicationUri (ou Id do catálogo)
        public string Url { get; init; } = "";     // URL alvo
        public SessionState State { get; init; }
        public DateTime? ConnectedSinceUtc { get; init; }
        public DateTime? LastKeepAliveUtc { get; init; }
        public string? LastError { get; init; }
        public int ReconnectAttempts { get; init; }
    }

    public interface IOpcUaSessionPool
    {
        /// <summary>Retorna a sessão atual (se conectada). Nunca dispose essa sessão aqui fora; ela é gerenciada pelo pool.</summary>
        Task<Session?> TryGetSessionAsync(string id, CancellationToken ct = default);

        /// <summary>Snapshot de todos os hosts/sessões gerenciados.</summary>
        Task<IReadOnlyList<SessionSnapshot>> GetStatusesAsync(CancellationToken ct = default);
    }
}

