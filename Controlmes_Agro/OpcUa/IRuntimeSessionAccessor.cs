// OpcUa/IRuntimeSessionAccessor.cs
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua.Client;

namespace Controlmes_Agro.OpcUa
{
    /// <summary>
    /// Acesso seguro às sessões do runtime. Implementado pelo OpcUaRuntime.
    /// </summary>
    public interface IRuntimeSessionAccessor
    {
        /// <summary>
        /// Executa uma operação usando a sessão já conectada do CLP (chaveada pela URL canônica).
        /// Deve serializar acesso por sessão internamente (SemaphoreSlim), para não intercalar navegação/leitura com keepalive.
        /// Retorna default(TResult) se a sessão não existir.
        /// </summary>
        Task<TResult?> WithSessionAsync<TResult>(
            string urlCanonical,
            Func<Session, CancellationToken, Task<TResult>> op,
            CancellationToken ct);

        /// <summary>
        /// URLs canônicas atualmente conectadas no runtime.
        /// </summary>
        Task<IReadOnlyList<string>> GetConnectedUrlsAsync(CancellationToken ct);
    }
}
