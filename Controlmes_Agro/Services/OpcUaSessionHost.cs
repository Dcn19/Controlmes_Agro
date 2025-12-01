// Services/OpcUaSessionHost.cs
using System;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua;
using Opc.Ua.Client;

namespace Controlmes_Agro.OpcUa
{
    /// <summary>Gerencia uma sessão OPC UA persistente para um único CLP (id/url).</summary>
    public sealed class OpcUaSessionHost : IAsyncDisposable
    {
        private readonly string _id;
        private readonly string _url;
        private readonly OpcUaClientFactory _factory;

        private readonly SemaphoreSlim _sync = new(1, 1);
        private readonly object _keepAliveLock = new();
        private CancellationTokenSource? _cts;
        private Task? _runner;

        private Opc.Ua.Client.Session? _session;
        private SessionReconnectHandler? _reconnectHandler;
        private int _reconnectAttempts;
        private SessionState _state = SessionState.Stopped;
        private DateTime? _connectedSinceUtc;
        private DateTime? _lastKeepAliveUtc;
        private string? _lastError;

        public string Id => _id;
        public string Url => _url;

        public OpcUaSessionHost(string id, string url, OpcUaClientFactory factory)
        {
            _id = id ?? throw new ArgumentNullException(nameof(id));
            _url = url?.Trim() ?? throw new ArgumentNullException(nameof(url));
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public SessionState State => _state;

        public async Task StartAsync(CancellationToken ct = default)
        {
            await _sync.WaitAsync(ct);
            try
            {
                if (_runner != null) return;
                _cts = new CancellationTokenSource();
                _runner = Task.Run(() => RunAsync(_cts.Token));
            }
            finally
            {
                _sync.Release();
            }
        }

        public async Task StopAsync(CancellationToken ct = default)
        {
            await _sync.WaitAsync(ct);
            try
            {
                _cts?.Cancel();
            }
            finally
            {
                _sync.Release();
            }

            if (_runner != null)
            {
                try { await _runner.ConfigureAwait(false); } catch { /* ignore */ }
            }

            await _sync.WaitAsync(ct);
            try
            {
                _runner = null;
                _cts?.Dispose();
                _cts = null;
                await CloseSessionAsync();
                _state = SessionState.Stopped;
            }
            finally
            {
                _sync.Release();
            }
        }

        private async Task RunAsync(CancellationToken ct)
        {
            var jitter = new Random();
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    _state = SessionState.Connecting;
                    _lastError = null;

                    var appCfg = await _factory.GetApplicationConfigurationAsync(ct);
                    var epCfg = await _factory.GetEndpointConfigurationAsync(ct);

                    // Seleciona endpoint (com segurança) e configura
                    var endpoint = CoreClientUtils.SelectEndpoint(_url, useSecurity: true, 15000);
                    var configured = new ConfiguredEndpoint(null, endpoint, epCfg);

                    // Cria sessão
                    var s = await Opc.Ua.Client.Session.Create(
                        appCfg,
                        configured,
                        updateBeforeConnect: false,
                        sessionName: $"Sessao_{_id}",
                        sessionTimeout: (uint)appCfg.ClientConfiguration.DefaultSessionTimeout,
                        identity: new UserIdentity(new AnonymousIdentityToken()),
                        preferredLocales: null);

                    // KeepAlive
                    s.KeepAlive += OnKeepAlive; // ← assinatura com ISession abaixo
                    _session = s;
                    _connectedSinceUtc = DateTime.UtcNow;
                    _lastKeepAliveUtc = _connectedSinceUtc;
                    _reconnectAttempts = 0;
                    _state = SessionState.Connected;

                    // Loop até cancelar
                    while (!ct.IsCancellationRequested)
                    {
                        await Task.Delay(1000, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _state = SessionState.Faulted;
                    await CloseSessionAsync();
                }

                // Backoff exponencial simples com jitter
                var delayMs = Math.Min(30_000, 1000 * (int)Math.Pow(2, Math.Min(_reconnectAttempts, 5)));
                delayMs += jitter.Next(0, 500);
                _reconnectAttempts++;
                try { await Task.Delay(delayMs, ct); } catch { break; }
            }
        }

        // Assinatura compatível com KeepAliveEventHandler da sua versão (ISession, KeepAliveEventArgs)
        private void OnKeepAlive(Opc.Ua.Client.ISession sender, Opc.Ua.Client.KeepAliveEventArgs e)
        {
            if (e == null) return;

            // e.Status é ServiceResult
            if (Opc.Ua.ServiceResult.IsGood(e.Status))
            {
                _lastKeepAliveUtc = DateTime.UtcNow;
                return;
            }

            // Inicia um ReconnectHandler (thread-safe)
            lock (_keepAliveLock)
            {
                if (_reconnectHandler != null) return;

                _reconnectAttempts++;
                _state = SessionState.Connecting;

                _reconnectHandler = new SessionReconnectHandler();

                // BeginReconnect exige Session concreto → cast seguro de ISession para Session
                if (sender is Opc.Ua.Client.Session sess)
                {
                    _reconnectHandler.BeginReconnect(sess, 5000, OnReconnectComplete);
                }
                else
                {
                    _lastError = "KeepAlive sender não é Session.";
                    _state = SessionState.Faulted;
                }
            }
        }

        private void OnReconnectComplete(object? sender, EventArgs e)
        {
            lock (_keepAliveLock)
            {
                try
                {
                    if (_reconnectHandler == null) return;

                    var recoveredAny = _reconnectHandler.Session;
                    _reconnectHandler.Dispose();
                    _reconnectHandler = null;

                    if (recoveredAny is Opc.Ua.Client.Session sess)
                    {
                        _session = sess;
                        _state = SessionState.Connected;
                        _lastKeepAliveUtc = DateTime.UtcNow;
                        return;
                    }

                    _state = SessionState.Faulted;
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _state = SessionState.Faulted;
                }
            }
        }

        private async Task CloseSessionAsync()
        {
            try
            {
                var h = _reconnectHandler;
                if (h != null)
                {
                    try { h.Dispose(); } catch { }
                    _reconnectHandler = null;
                }

                var s = _session;
                if (s != null)
                {
                    try { s.Close(); } catch { }
                    try { s.Dispose(); } catch { }
                }
            }
            finally
            {
                _session = null;
                _connectedSinceUtc = null;
                _lastKeepAliveUtc = null;
            }
            await Task.CompletedTask;
        }

        public Opc.Ua.Client.Session? CurrentSession => _session; // NUNCA dispose aqui fora

        public SessionSnapshot GetSnapshot()
        {
            return new SessionSnapshot
            {
                Id = _id,
                Url = _url,
                State = _state,
                ConnectedSinceUtc = _connectedSinceUtc,
                LastKeepAliveUtc = _lastKeepAliveUtc,
                LastError = _lastError,
                ReconnectAttempts = _reconnectAttempts
            };
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync();
            _sync.Dispose();
        }
    }
}
