// Services/OpcUaRuntime.cs
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua.Client;

namespace Controlmes_Agro.OpcUa
{
    /// <summary>
    /// Orquestra e mantém 1 sessão por CLP ativo do catálogo (IClpRegistry).
    /// Inicia somente quando StartAsync() for chamado (lazy start).
    /// Expõe acesso seguro às sessões (IRuntimeSessionAccessor).
    /// </summary>
    public sealed class OpcUaRuntime :
        IOpcUaSessionPool,
        IOpcUaRuntimeControl,
        IRuntimeSessionAccessor,
        IAsyncDisposable
    {
        private readonly IClpRegistry _registry;
        private readonly OpcUaClientFactory _factory;

        // Hosts chaveados por ID (esperado = URL canônica)
        private readonly ConcurrentDictionary<string, OpcUaSessionHost> _hosts =
            new(StringComparer.OrdinalIgnoreCase);

        // Um lock por sessão para serializar navegação/leitura com o keepalive
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _sessionLocks =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly SemaphoreSlim _reconcileLock = new(1, 1);

        private Task? _loop;
        private CancellationTokenSource? _cts;
        private readonly TimeSpan _reconcileInterval = TimeSpan.FromSeconds(20);

        public OpcUaRuntime(IClpRegistry registry, OpcUaClientFactory factory)
        {
            _registry = registry;
            _factory = factory;
        }

        public bool IsRunning => _loop != null && !_loop.IsCompleted;

        public async Task StartAsync(CancellationToken ct = default)
        {
            if (IsRunning) return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            _loop = Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        await _reconcileLock.WaitAsync(token);
                        try
                        {
                            await ReconcileAsync(token);
                        }
                        finally
                        {
                            _reconcileLock.Release();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch
                    {
                        // ignora e tenta no próximo ciclo
                    }

                    try { await Task.Delay(_reconcileInterval, token); }
                    catch { break; }
                }

                // Encerrar todos na parada
                foreach (var host in _hosts.Values.ToList())
                {
                    try { await host.StopAsync(token); } catch { /* ignore */ }
                    try { await host.DisposeAsync(); } catch { /* ignore */ }
                }
                _hosts.Clear();

                // Limpa locks
                foreach (var kv in _sessionLocks)
                {
                    try { kv.Value.Dispose(); } catch { /* ignore */ }
                }
                _sessionLocks.Clear();
            }, token);

            await Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken ct = default)
        {
            if (!IsRunning) return;
            _cts?.Cancel();
            try { if (_loop != null) await _loop.ConfigureAwait(false); } catch { /* ignore */ }
            _loop = null;
            _cts?.Dispose();
            _cts = null;
        }

        private async Task ReconcileAsync(CancellationToken ct)
        {
            var all = await _registry.GetAllAsync(ct);

            // Somente ativos e com URL válida; normaliza Id/Url para canônica (barra final)
            var active = all
                .Where(i => !i.Disabled && !string.IsNullOrWhiteSpace(i.Url))
                .Select(i => new { Id = Canon(i.Id), Url = Canon(i.Url!) })
                .ToList();

            // Start/Update
            foreach (var it in active)
            {
                var idKey = it.Id;   // deve ser a URL canônica
                var urlKey = it.Url; // idem

                if (_hosts.TryGetValue(idKey, out var existing))
                {
                    if (!string.Equals(existing.Url, urlKey, StringComparison.OrdinalIgnoreCase))
                    {
                        // URL mudou para o mesmo Id -> recicla host
                        try { await existing.StopAsync(ct); } catch { /* ignore */ }
                        try { await existing.DisposeAsync(); } catch { /* ignore */ }
                        _hosts.TryRemove(idKey, out _);

                        var fresh = new OpcUaSessionHost(idKey, urlKey, _factory);
                        _hosts[idKey] = fresh;
                        await fresh.StartAsync(ct);
                    }
                    // else: já consistente
                }
                else
                {
                    var host = new OpcUaSessionHost(idKey, urlKey, _factory);
                    _hosts[idKey] = host;
                    await host.StartAsync(ct);
                }

                // Garante lock por sessão
                _sessionLocks.GetOrAdd(idKey, _ => new SemaphoreSlim(1, 1));
            }

            // Stop removidos/desabilitados
            var idsActive = new HashSet<string>(active.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _hosts)
            {
                if (!idsActive.Contains(kv.Key))
                {
                    var host = kv.Value;
                    try { await host.StopAsync(ct); } catch { /* ignore */ }
                    try { await host.DisposeAsync(); } catch { /* ignore */ }
                    _hosts.TryRemove(kv.Key, out _);

                    if (_sessionLocks.TryRemove(kv.Key, out var sem))
                    {
                        try { sem.Dispose(); } catch { /* ignore */ }
                    }
                }
            }
        }

        // ================= IOpcUaSessionPool =================
        public Task<Session?> TryGetSessionAsync(string id, CancellationToken ct = default)
        {
            var key = Canon(id);
            if (_hosts.TryGetValue(key, out var host))
                return Task.FromResult(host.CurrentSession);
            return Task.FromResult<Session?>(null);
        }

        public Task<IReadOnlyList<SessionSnapshot>> GetStatusesAsync(CancellationToken ct = default)
        {
            var list = _hosts.Values
                .Select(h => h.GetSnapshot())
                .OrderBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return Task.FromResult<IReadOnlyList<SessionSnapshot>>(list);
        }

        // ================= IRuntimeSessionAccessor =================
        public async Task<TResult?> WithSessionAsync<TResult>(
            string urlCanonical,
            Func<Session, CancellationToken, Task<TResult>> op,
            CancellationToken ct)
        {
            // 1) Resolve o host pela chave direta (URL canônica) ou por fallback por Url
            var key = Canon(urlCanonical);

            if (!TryResolveHostByUrl(key, out var host, out var lockKey))
                return default;

            // 2) Gate por sessão + pequenos retries (para atravessar janelas de reconexão)
            var gate = _sessionLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));

            const int maxAttempts = 3;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                await gate.WaitAsync(ct);
                try
                {
                    var session = host.CurrentSession;
                    if (session != null && session.Connected)
                    {
                        return await op(session, ct).ConfigureAwait(false);
                    }
                }
                finally
                {
                    gate.Release();
                }

                // Se não conseguiu, espera um pouquinho e tenta de novo
                if (attempt < maxAttempts)
                    await Task.Delay(150, ct);
            }

            return default;
        }

        public Task<IReadOnlyList<string>> GetConnectedUrlsAsync(CancellationToken ct)
        {
            var urls = new List<string>();
            foreach (var kv in _hosts)
            {
                var snap = kv.Value.GetSnapshot();
                if (snap.State == SessionState.Connected)
                    urls.Add(Canon(snap.Url ?? kv.Key));
            }

            urls = urls
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(u => u, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Task.FromResult<IReadOnlyList<string>>(urls);
        }

        // ================= Helpers =================
        private static string Canon(string s)
        {
            var v = (s ?? string.Empty).Trim();
            return v.EndsWith("/", StringComparison.Ordinal) ? v : (v + "/");
        }

        private bool TryResolveHostByUrl(string urlKey, out OpcUaSessionHost host, out string lockKey)
        {
            // 1) Tenta chave direta (mais comum): Id == URL
            if (_hosts.TryGetValue(urlKey, out host))
            {
                lockKey = urlKey;
                return true;
            }

            // 2) Fallback: procura host pelo Url (casos de chave desincronizada)
            host = _hosts.Values.FirstOrDefault(h =>
                string.Equals(Canon(h.Url), urlKey, StringComparison.OrdinalIgnoreCase));

            if (host != null)
            {
                // Usa o Id do host como chave do lock
                lockKey = Canon(host.Id ?? host.Url);
                return true;
            }

            lockKey = urlKey;
            return false;
        }

        // ================= IAsyncDisposable =================
        public async ValueTask DisposeAsync()
        {
            await StopAsync();
        }
    }
}
