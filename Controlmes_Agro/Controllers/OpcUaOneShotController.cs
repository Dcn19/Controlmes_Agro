// Controllers/OpcUaOneShotController.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Controlmes_Agro.OpcUa;

namespace Controlmes_Agro.Controllers
{
    [ApiController]
    [Route("api/opcua")]
    [Produces("application/json")]
    public class OpcUaOneShotController : ControllerBase
    {
        private readonly IOpcUaOneShotConnector _oneShot;
        private readonly IClpRegistry _registry;
        private readonly IOpcUaRuntimeControl _runtime;
        private readonly IOpcUaSessionPool _pool; // <- adicionado para status/snapshot

        public OpcUaOneShotController(
            IOpcUaOneShotConnector oneShot,
            IClpRegistry registry,
            IOpcUaRuntimeControl runtime,
            IOpcUaSessionPool pool)
        {
            _oneShot = oneShot;
            _registry = registry;
            _runtime = runtime;
            _pool = pool;
        }

        // ======================= CONECTAR (ATUALIZADO: CADASTRA SE NOVO E OK + NICKNAME) =======================
        /// <summary>
        /// Ativa/aplica apenas os IDs/URLs informados (não desabilita ninguém).
        /// - Se a URL JÁ existir: marca Disabled=false, normaliza Id/Url e atualiza Nickname (se fornecido).
        /// - Se a URL NÃO existir: faz one-shot OBRIGATÓRIO; SÓ cadastra se conectar com sucesso (grava metadados + Nickname) e sai habilitado.
        /// - applyNow=true reinicia runtime na hora; senão apenas garante que está rodando.
        /// </summary>
        [HttpPost("connect")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        public async Task<IActionResult> Connect([FromBody] ConnectRequest req, CancellationToken ct = default)
        {
            req ??= new ConnectRequest();

            var ids = (req.Ids ?? new List<string>())
                .Select(Canon)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ids.Count == 0)
            {
                return BadRequest(new
                {
                    status = 400,
                    message = "Informe ao menos um ID/URL em 'ids'.",
                    example = new { ids = new[] { "opc.tcp://192.168.100.248:4840/" }, nicknames = new[] { "PRIMEIRO" } }
                });
            }

            // Mapa URL -> Nickname (alinhado por índice, ignorando vazios)
            var nicknameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (req.Nicknames != null && req.Nicknames.Count > 0)
            {
                for (int i = 0; i < ids.Count && i < req.Nicknames.Count; i++)
                {
                    var nick = (req.Nicknames[i] ?? "").Trim();
                    if (!string.IsNullOrWhiteSpace(nick))
                        nicknameMap[ids[i]] = nick;
                }
            }

            var all = (await _registry.GetAllAsync(ct)).ToList();
            var existingSet = new HashSet<string>(
                all.Where(e => !string.IsNullOrWhiteSpace(e.Url)).Select(e => Canon(e.Url!)),
                StringComparer.OrdinalIgnoreCase
            );

            var created = new List<string>();           // novos cadastrados com sucesso
            var failedToRegister = new List<string>();  // novos que falharam (não cadastrados)
            var enabled = new List<string>();           // existentes que foram habilitados
            var alreadyEnabled = new List<string>();    // existentes já habilitados
            var nicknamesSet = new List<object>();      // { url, nickname } atualizados
            var nicknamesIgnored = new List<string>();  // urls sem nickname fornecido

            // ----- EXISTENTES: habilitar + atualizar nickname (se fornecido) -----
            var existingRequested = ids.Where(u => existingSet.Contains(u)).ToList();
            foreach (var url in existingRequested)
            {
                var hits = all.Where(e => string.Equals(Canon(e.Url ?? ""), url, StringComparison.OrdinalIgnoreCase)).ToList();
                var changed = false;
                foreach (var e in hits)
                {
                    // Normaliza chave e habilita
                    if (!string.Equals(e.Id, url, StringComparison.OrdinalIgnoreCase)) e.Id = url;
                    if (!string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase)) e.Url = url;

                    if (e.Disabled)
                    {
                        e.Disabled = false;
                        changed = true;
                    }

                    // Nickname (se veio)
                    if (nicknameMap.TryGetValue(url, out var nick))
                    {
                        if (!string.Equals(e.Nickname, nick, StringComparison.Ordinal))
                        {
                            e.Nickname = nick;
                            changed = true;
                            nicknamesSet.Add(new { url, nickname = nick });
                        }
                    }
                    else
                    {
                        nicknamesIgnored.Add(url);
                    }

                    await _registry.AddOrUpdateAsync(e, ct);
                }
                if (changed) enabled.Add(url); else alreadyEnabled.Add(url);
            }

            // ----- NOVOS: one-shot obrigatório, cadastra só se sucesso (com nickname se houver) -----
            var newUrls = ids.Where(u => !existingSet.Contains(u)).ToList();

            int dop = (req.MaxDegreeOfParallelism is > 0 and <= 16) ? req.MaxDegreeOfParallelism!.Value : 4;
            var sem = new SemaphoreSlim(dop, dop);
            var probeTasks = new List<Task<MultiConnectItem>>();

            // probes obrigatórios dos novos
            foreach (var url in newUrls)
            {
                probeTasks.Add(ProbeAsync(
                    new Target(url, url),
                    sem,
                    new MultiConnectRequest
                    {
                        Username = req.Username,
                        Password = req.Password,
                        ConfigPath = req.ConfigPath,
                        IncludeLogs = req.IncludeLogs
                    },
                    ct));
            }

            // probes opcionais dos existentes (se requisitado)
            if (req.DoProbe ?? true)
            {
                foreach (var url in existingRequested)
                {
                    probeTasks.Add(ProbeAsync(
                        new Target(url, url),
                        sem,
                        new MultiConnectRequest
                        {
                            Username = req.Username,
                            Password = req.Password,
                            ConfigPath = req.ConfigPath,
                            IncludeLogs = req.IncludeLogs
                        },
                        ct));
                }
            }

            var probeResults = (probeTasks.Count > 0) ? await Task.WhenAll(probeTasks) : Array.Empty<MultiConnectItem>();

            // Persistir NOVOS somente quando sucesso (com Nickname)
            foreach (var pr in probeResults.Where(p => newUrls.Contains(p.ServerUrl, StringComparer.OrdinalIgnoreCase)))
            {
                if (pr.Success)
                {
                    nicknameMap.TryGetValue(pr.ServerUrl, out var nick);

                    var entry = new ClpRegistryEntry
                    {
                        Id = pr.ServerUrl,                  // URL canônica como Id
                        Url = pr.ServerUrl,
                        SecurityPolicy = pr.SecurityPolicy,
                        SecurityMode = pr.SecurityMode,
                        Auth = pr.Auth,
                        ServerAppUri = pr.ServerAppUri,
                        ServerProductUri = pr.ServerProductUri,
                        LastSuccessUtc = DateTime.UtcNow,
                        Disabled = false,
                        Nickname = string.IsNullOrWhiteSpace(nick) ? null : nick
                    };
                    await _registry.AddOrUpdateAsync(entry, ct);
                    created.Add(pr.ServerUrl);

                    if (!string.IsNullOrWhiteSpace(entry.Nickname))
                        nicknamesSet.Add(new { url = pr.ServerUrl, nickname = entry.Nickname });
                    else
                        nicknamesIgnored.Add(pr.ServerUrl);
                }
                else
                {
                    failedToRegister.Add(pr.ServerUrl);
                }
            }

            // runtime
            if (req.ApplyNow ?? false)
            {
                if (_runtime.IsRunning) await _runtime.StopAsync(ct);
                await _runtime.StartAsync(ct);
            }
            else
            {
                if (!_runtime.IsRunning) await _runtime.StartAsync(ct);
            }

            return Ok(new
            {
                status = 200,
                message = "Conexões aplicadas. URLs novas cadastradas somente quando o one-shot teve sucesso. Nicknames atualizados quando fornecidos.",
                runtimeRunning = _runtime.IsRunning,
                totals = new
                {
                    requested = ids.Count,
                    created = created.Count,
                    enabled = enabled.Count,
                    alreadyEnabled = alreadyEnabled.Count,
                    failedToRegister = failedToRegister.Count,
                    probeOk = probeResults.Count(p => p.Success),
                    probeFail = probeResults.Count(p => !p.Success),
                    nicknamesSet = nicknamesSet.Count,
                    nicknamesIgnored = nicknamesIgnored.Count
                },
                created,
                enabled,
                alreadyEnabled,
                failedToRegister,
                probeResults,
                nicknamesSet,
                nicknamesIgnored
            });
        }

        // ======================= DESCONEXÃO PONTUAL =======================
        [HttpPost("disconnect")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        public async Task<IActionResult> Disconnect([FromBody] DisconnectRequest req, CancellationToken ct = default)
        {
            req ??= new DisconnectRequest();

            var targets = (req.Ids ?? new List<string>())
                .Select(Canon)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (targets.Count == 0)
            {
                return BadRequest(new
                {
                    status = 400,
                    message = "Informe ao menos um ID/URL em 'ids'.",
                    example = new { ids = new[] { "opc.tcp://192.168.100.60:4840/" } }
                });
            }

            var all = (await _registry.GetAllAsync(ct)).ToList();

            var disabled = new List<string>();
            var alreadyDisabled = new List<string>();
            var missing = new List<string>();

            foreach (var url in targets)
            {
                var hits = all.Where(e => string.Equals(Canon(e.Url ?? ""), url, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hits.Count == 0)
                {
                    missing.Add(url);
                    continue;
                }

                var changed = false;
                foreach (var e in hits)
                {
                    if (!string.Equals(e.Id, url, StringComparison.OrdinalIgnoreCase)) e.Id = url;
                    if (!string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase)) e.Url = url;

                    if (!e.Disabled)
                    {
                        e.Disabled = true;
                        changed = true;
                    }
                    await _registry.AddOrUpdateAsync(e, ct);
                }
                if (changed) disabled.Add(url); else alreadyDisabled.Add(url);
            }

            if (req.ApplyNow ?? false)
            {
                if (_runtime.IsRunning) await _runtime.StopAsync(ct);
                await _runtime.StartAsync(ct);
            }
            else
            {
                if (!_runtime.IsRunning) await _runtime.StartAsync(ct);
            }

            return Ok(new
            {
                status = 200,
                message = "Desconexão aplicada ao catálogo.",
                runtimeRunning = _runtime.IsRunning,
                totals = new
                {
                    requested = targets.Count,
                    disabled = disabled.Count,
                    alreadyDisabled = alreadyDisabled.Count,
                    missing = missing.Count
                },
                disabled,
                alreadyDisabled,
                missing
            });
        }

        // ======================= LISTAR CONEXÕES DO CATÁLOGO =======================
        /// <summary>
        /// GET /api/opcua/registry
        /// Lista todas as conexões do catálogo com url, nickname e disabled.
        /// </summary>
        [HttpGet("registry")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        public async Task<IActionResult> ListRegistry(CancellationToken ct = default)
        {
            var all = await _registry.GetAllAsync(ct);

            var items = all
                .Where(e => !string.IsNullOrWhiteSpace(e.Url))
                .Select(e => new
                {
                    url = e.Url!,
                    nickname = string.IsNullOrWhiteSpace(e.Nickname) ? null : e.Nickname,
                    disabled = e.Disabled
                })
                .OrderBy(x => x.url)
                .ToList();

            return Ok(new
            {
                status = 200,
                message = "Catálogo de conexões carregado.",
                count = items.Count,
                items
            });
        }


        // ======================= REMOVER CONEXÕES DO CATÁLOGO (HARD/SOFT DELETE) =======================
        /// <summary>
        /// DELETE /api/opcua/registry
        /// Remove entradas do catálogo por URL e/ou apelido.
        /// HardDelete=true apaga do arquivo; HardDelete=false apenas marca Disabled=true.
        /// applyNow: reinicia runtime para reconciliar.
        /// </summary>
        [HttpDelete("registry")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        public async Task<IActionResult> DeleteConnections([FromBody] DeleteConnectionsRequest req, CancellationToken ct = default)
        {
            req ??= new DeleteConnectionsRequest();

            var ids = (req.Ids ?? new())
                .Select(Canon)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var nicks = (req.Nicknames ?? new())
                .Select(s => (s ?? "").Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ids.Count == 0 && nicks.Count == 0)
            {
                return BadRequest(new
                {
                    status = 400,
                    message = "Informe pelo menos uma URL em 'ids' ou um apelido em 'nicknames'."
                });
            }

            var all = (await _registry.GetAllAsync(ct)).ToList();
            if (all.Count == 0)
            {
                return Ok(new
                {
                    status = 200,
                    message = "Catálogo vazio. Nada a remover.",
                    removed = Array.Empty<object>(),
                    disabled = Array.Empty<object>()
                });
            }

            // Seleciona alvos por URL ou apelido
            var matchByUrl = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            var matchByNick = new HashSet<string>(nicks, StringComparer.OrdinalIgnoreCase);

            var targets = all.Where(e =>
                (!string.IsNullOrWhiteSpace(e.Url) && matchByUrl.Contains(Canon(e.Url))) ||
                (!string.IsNullOrWhiteSpace(e.Nickname) && matchByNick.Contains(e.Nickname!.Trim()))
            ).ToList();

            if (targets.Count == 0)
            {
                return Ok(new
                {
                    status = 200,
                    message = "Nenhuma conexão correspondente encontrada.",
                    removed = Array.Empty<object>(),
                    disabled = Array.Empty<object>()
                });
            }

            var removed = new List<object>();
            var disabledList = new List<object>();

            if (req.HardDelete)
            {
                // HARD DELETE: remove individualmente (não usamos SaveAllAsync)
                foreach (var e in targets)
                {
                    // Remove por Id (URL canônica). Caso sua implementação remova por URL, está coerente.
                    var key = Canon(e.Id ?? e.Url ?? "");
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        await _registry.RemoveAsync(key, ct);
                        removed.Add(new { url = e.Url, nickname = e.Nickname });
                    }
                }
            }
            else
            {
                // SOFT DELETE: apenas marca Disabled=true e persiste
                foreach (var e in targets)
                {
                    if (!e.Disabled)
                    {
                        e.Disabled = true;
                        disabledList.Add(new { url = e.Url, nickname = e.Nickname });
                        await _registry.AddOrUpdateAsync(e, ct);
                    }
                }
            }

            // Reconciliar runtime
            if (req.ApplyNow)
            {
                if (_runtime.IsRunning) await _runtime.StopAsync(ct);
                await _runtime.StartAsync(ct);
            }
            else
            {
                if (!_runtime.IsRunning) await _runtime.StartAsync(ct);
            }

            return Ok(new
            {
                status = 200,
                message = req.HardDelete
                    ? "Conexões removidas do catálogo (hard delete)."
                    : "Conexões desabilitadas no catálogo (soft delete).",
                runtimeRunning = _runtime.IsRunning,
                totals = new
                {
                    requestedIds = ids.Count,
                    requestedNicknames = nicks.Count,
                    matched = targets.Count,
                    removed = removed.Count,
                    disabled = disabledList.Count
                },
                removed,
                disabled = disabledList
            });
        }

        // ======================= APLICAR AOS HABILITADOS (ANTES ERA OpcUaConnectEnabledController) =======================
        /// <summary>
        /// GET /api/opcua/connect-enabled
        /// Lê o catálogo, seleciona apenas os CLPs com Disabled=false e aplica no runtime.
        /// Sem parâmetros. Não faz probe e não altera o catálogo.
        /// Agora também retorna os apelidos (nicknames) dos CLPs habilitados.
        /// </summary>
        [HttpGet("connect-enabled")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        public async Task<IActionResult> ConnectEnabled(CancellationToken ct = default)
        {
            // 1) Carrega URLs habilitadas do catálogo
            var all = await _registry.GetAllAsync(ct);

            // Considera somente os habilitados e com URL
            var enabledEntries = all
                .Where(i => !i.Disabled && !string.IsNullOrWhiteSpace(i.Url))
                .ToList();

            // Agrupa por URL canônica para montar:
            //  - targets (apenas URLs em string, como antes)
            //  - targetsWithNicknames (url + nickname)
            //  - dicionário para lookup de nickname por URL canônica
            var targetsWithNicknames = enabledEntries
                .Select(i => new { Url = Canon(i.Url!), Nickname = (i.Nickname is string n && !string.IsNullOrWhiteSpace(n)) ? n : null })
                .GroupBy(x => x.Url, StringComparer.OrdinalIgnoreCase)
                .Select(g => new
                {
                    url = g.Key,
                    nickname = g.Select(x => x.Nickname).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                })
                .OrderBy(x => x.url)
                .ToList();

            var enabledUrls = targetsWithNicknames.Select(x => x.url).ToList();

            // Mapa rápido url-canônica -> nickname (pode ser null)
            var nicknameByUrl = targetsWithNicknames.ToDictionary(
                x => x.url,
                x => x.nickname,
                StringComparer.OrdinalIgnoreCase
            );

            if (enabledUrls.Count == 0)
            {
                return Ok(new
                {
                    status = 200,
                    message = "Nenhum CLP habilitado no catálogo.",
                    runtimeRunning = _runtime.IsRunning,
                    totalEnabled = 0,
                    targets = Array.Empty<string>(),
                    targetsWithNicknames = Array.Empty<object>(),
                    statuses = Array.Empty<object>()
                });
            }

            // 2) Aplica no runtime imediatamente (restart leve para reconciliar já)
            if (_runtime.IsRunning) await _runtime.StopAsync(ct);
            await _runtime.StartAsync(ct);

            // 3) Snapshot apenas dos habilitados
            var snaps = await _pool.GetStatusesAsync(ct);
            var lookup = new HashSet<string>(enabledUrls, StringComparer.OrdinalIgnoreCase);

            var statuses = snaps
                .Where(s => lookup.Contains(Canon(s.Url)))
                .Select(s =>
                {
                    var urlCanon = Canon(s.Url);
                    nicknameByUrl.TryGetValue(urlCanon, out var nick);
                    return new
                    {
                        s.Id,
                        s.Url,
                        nickname = nick,                    // <= Apelido resolvido do catálogo
                        state = s.State.ToString(),
                        s.ConnectedSinceUtc,
                        s.LastKeepAliveUtc,
                        s.ReconnectAttempts,
                        s.LastError
                    };
                })
                .OrderBy(s => s.Url)
                .ToList();

            return Ok(new
            {
                status = 200,
                message = "Runtime aplicado aos CLPs habilitados do catálogo.",
                runtimeRunning = _runtime.IsRunning,
                totalEnabled = enabledUrls.Count,
                targets = enabledUrls,                    // compatibilidade
                targetsWithNicknames,                    // novo: url + nickname
                statuses                                 // agora contém 'nickname' também
            });
        }

        // ======================= SNAPSHOT DE STATUS (ANTES ERA OpcUaStatusController) =======================
        /// <summary>
        /// GET /api/opcua/status
        /// Snapshot do estado das sessões persistentes.
        /// Use ?onlyConnected=true para listar só as conectadas.
        /// </summary>
        [HttpGet("status")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        public async Task<IActionResult> GetStatus([FromQuery] bool onlyConnected = false, CancellationToken ct = default)
        {
            var list = await _pool.GetStatusesAsync(ct);
            var filtered = onlyConnected
                ? list.Where(s => s.State == SessionState.Connected).ToList()
                : list.ToList();

            var items = filtered.Select(s => new
            {
                // Força a identidade pública a ser a URL (Id do catálogo)
                id = s.Url,
                url = s.Url,
                state = s.State.ToString(),
                s.ConnectedSinceUtc,
                s.LastKeepAliveUtc,
                s.ReconnectAttempts,
                s.LastError
            });

            return Ok(new
            {
                status = 200,
                message = "Snapshot das sessões persistentes.",
                runtimeRunning = _runtime.IsRunning,
                count = filtered.Count,
                items
            });
        }

        // ----------------------- Helpers -----------------------
        private static string Canon(string? url)
        {
            var t = (url ?? string.Empty).Trim();
            return t.EndsWith("/", StringComparison.Ordinal) ? t : t + "/";
        }

        private async Task<MultiConnectItem> ProbeAsync(Target t, SemaphoreSlim sem, MultiConnectRequest req, CancellationToken ct)
        {
            await sem.WaitAsync(ct);
            try
            {
                var r = await _oneShot.ConnectOnceAsync(
                    serverUrl: t.Url,
                    username: req.Username,
                    password: req.Password,
                    configPath: req.ConfigPath,
                    ct: ct);

                return new MultiConnectItem
                {
                    RegistryId = t.Url,
                    ServerUrl = Canon(t.Url),
                    Success = r.Success,
                    Endpoint = r.SelectedEndpointUrl != null ? Canon(r.SelectedEndpointUrl) : null,
                    SecurityPolicy = r.SecurityPolicy,
                    SecurityMode = r.SecurityMode.ToString(),
                    Auth = r.AuthenticationUsed,
                    ServerAppUri = r.ServerApplicationUri,
                    ServerProductUri = r.ServerProductUri,
                    ServerTimeUtc = r.ServerCurrentTimeUtc,
                    Error = r.Success ? null : r.Error,
                    Logs = req.IncludeLogs ? (r.Logs ?? Array.Empty<string>()) : Array.Empty<string>()
                };
            }
            catch (OperationCanceledException)
            {
                return new MultiConnectItem { RegistryId = t.Url, ServerUrl = t.Url, Success = false, Error = "Cancelado." };
            }
            catch (Exception ex)
            {
                return new MultiConnectItem { RegistryId = t.Url, ServerUrl = t.Url, Success = false, Error = ex.Message };
            }
            finally
            {
                sem.Release();
            }
        }

        private readonly record struct Target(string? Id, string Url);
    }

    // ======================= MODELS =======================

    public sealed class MultiConnectRequest
    {
        public List<string> ServerUrls { get; set; } = new();
        public string? Username { get; set; }
        public string? Password { get; set; }
        public string? ConfigPath { get; set; }
        public int? MaxDegreeOfParallelism { get; set; }
        public bool IncludeLogs { get; set; } = true;
    }

    public sealed class ConnectRequest
    {
        /// <summary>IDs/URLs a habilitar. Para URLs novas, one-shot é obrigatório.</summary>
        public List<string> Ids { get; set; } = new();

        /// <summary>Nicknames alinhados por índice com 'ids'. Ignorados se vazios.</summary>
        public List<string>? Nicknames { get; set; }

        /// <summary>Força aplicar no runtime imediatamente.</summary>
        public bool? ApplyNow { get; set; }

        /// <summary>Faz probe nos existentes? (padrão: true). Para URLs novas o probe é sempre executado.</summary>
        public bool? DoProbe { get; set; } = true;

        /// <summary>Credenciais para one-shot/probe.</summary>
        public string? Username { get; set; }
        public string? Password { get; set; }
        public string? ConfigPath { get; set; }

        public int? MaxDegreeOfParallelism { get; set; }
        public bool IncludeLogs { get; set; } = true;
    }

    public sealed class DisconnectRequest
    {
        public List<string> Ids { get; set; } = new();
        public bool? ApplyNow { get; set; }
    }

    public sealed class DeleteConnectionsRequest
    {
        /// <summary>URLs/IDs a remover (use a URL canônica opc.tcp://.../).</summary>
        public List<string> Ids { get; set; } = new();

        /// <summary>Apelidos a remover (o front garante unicidade).</summary>
        public List<string>? Nicknames { get; set; }

        /// <summary>Se true, APAGA do arquivo (hard delete). Se false, apenas Disabled=true (soft delete).</summary>
        public bool HardDelete { get; set; } = true;

        /// <summary>Se true, reinicia o runtime imediatamente para reconciliar.</summary>
        public bool ApplyNow { get; set; } = true;
    }

    public sealed class MultiConnectItem
    {
        public string? RegistryId { get; set; }   // sempre URL
        public string ServerUrl { get; set; } = "";
        public bool Success { get; set; }
        public string? Endpoint { get; set; }
        public string? SecurityPolicy { get; set; }
        public string? SecurityMode { get; set; }
        public string? Auth { get; set; }
        public string? ServerAppUri { get; set; }
        public string? ServerProductUri { get; set; }
        public DateTime? ServerTimeUtc { get; set; }
        public string? Error { get; set; }
        public string[] Logs { get; set; } = Array.Empty<string>();
    }
}
