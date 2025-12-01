// Controllers/OpcUaDataBlocksController.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text; // NormalizationForm
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http; // StatusCodes
using Microsoft.Extensions.Hosting;
using Controlmes_Agro.OpcUa;

using Opc.Ua;
using Opc.Ua.Client;

using Npgsql; // Postgres

// ==== Services reais (não recriar as interfaces) ====
using Controlmes_Agro.Services;        // IHistorianConnectionProvider
using Controlmes_Agro.Services.Tags;   // ITagsLookup

// ==== Aliases para desambiguar ====
using WebStatus = Microsoft.AspNetCore.Http.StatusCodes;
using UaStatus = Opc.Ua.StatusCodes;

namespace Controlmes_Agro.Controllers
{
    [ApiController]
    [Route("api/opcua/datablocks")]
    [Produces("application/json")]
    public class OpcUaDataBlocksController : ControllerBase
    {
        private readonly IOpcUaSessionPool _pool;
        private readonly IHostEnvironment _env;
        private readonly IRuntimeSessionAccessor? _runtimeAccessor;
        private readonly IClpRegistry _registry;

        private readonly ITagsLookup? _tagsLookup;
        private readonly IHistorianConnectionProvider? _histConn;

        private const int DefaultDop = 2;

        private static readonly Regex EquipamentoRegex =
            new Regex("ns=\\d+;s=\\\"(?<equip>[^\\\"]+)\\\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public OpcUaDataBlocksController(
            IOpcUaSessionPool pool,
            IHostEnvironment env,
            IEnumerable<IRuntimeSessionAccessor> accessors,
            IClpRegistry registry,
            IEnumerable<ITagsLookup>? lookups = null,
            IEnumerable<IHistorianConnectionProvider>? historian = null)
        {
            _pool = pool;
            _env = env;
            _runtimeAccessor = accessors.FirstOrDefault();
            _registry = registry;
            _tagsLookup = lookups?.FirstOrDefault();
            _histConn = historian?.FirstOrDefault();
        }

        // =======================================================================================
        // GET /api/opcua/datablocks/{nickname}/first-layer
        // =======================================================================================
        [HttpGet("{nickname}/first-layer")]
        [ProducesResponseType(WebStatus.Status200OK)]
        [ProducesResponseType(WebStatus.Status404NotFound)]
        [ProducesResponseType(WebStatus.Status409Conflict)]
        [ProducesResponseType(WebStatus.Status503ServiceUnavailable)]
        [ProducesResponseType(WebStatus.Status400BadRequest)]
        public async Task<IActionResult> GetFirstLayerByNickname(
            [FromRoute] string nickname,
            [FromQuery] string? nodeId,
            [FromQuery] string? tabela = null,
            [FromQuery] bool probeVariables = false,
            [FromQuery] bool debug = false,
            CancellationToken ct = default)
        {
            var targetNodeId = string.IsNullOrWhiteSpace(nodeId)
                ? "ns=3;s=DataBlocksInstance"
                : nodeId.Trim();

            if (!TryParseNodeId(targetNodeId, out _))
            {
                return BadRequest(ApiError(
                    400, "InvalidNodeId", $"NodeId inválido: '{targetNodeId}'. Ex.: ns=3;s=DataBlocksInstance"));
            }

            if (_runtimeAccessor is null)
            {
                return StatusCode((int)HttpStatusCode.ServiceUnavailable, ApiError(
                    503, "RuntimeUnavailable",
                    "Runtime de sessões indisponível. Habilite o runtime antes de navegar nós por apelido."));
            }

            // Resolve apelido -> URL única
            var all = (await _registry.GetAllAsync(ct))
                .Where(e => !string.IsNullOrWhiteSpace(e.Url))
                .ToList();

            var matches = all
                .Where(e => !string.IsNullOrWhiteSpace(e.Nickname)
                            && string.Equals(e.Nickname!.Trim(), nickname.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count == 0)
            {
                return NotFound(ApiError(
                    404, "NicknameNotFound", $"CLP com apelido '{nickname}' não encontrado no catálogo."));
            }

            var distinctUrls = matches.Select(e => CanonUrl(e.Url!)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinctUrls.Count > 1)
            {
                return StatusCode((int)HttpStatusCode.Conflict, new
                {
                    status = 409,
                    errorCode = "NicknameAmbiguous",
                    message = $"Mais de um CLP com o apelido '{nickname}'.",
                    urls = distinctUrls
                });
            }

            var url = distinctUrls[0];

            // Campos de diagnóstico (debug=true)
            string? debugResolvedTable = null;
            int? debugMarkedCount = null;
            string? debugPrimeiraTag = null;
            bool debugTagsLookupOk = _tagsLookup != null;
            bool debugHistConnOk = _histConn != null;

            try
            {
                var result = await _runtimeAccessor.WithSessionAsync(
                    url,
                    async (session, token) =>
                    {
                        if (!IsSessionUsable(session))
                            throw new ServiceResultException(UaStatus.BadNotConnected);

                        // 1) depth=1
                        var children = await GetOpcUaNodeHierarchyAsync(session, targetNodeId, depth: 1, probeVariables, token);

                        // 2) se Faceplate vazio, força depth=2
                        if ((children == null || children.Count == 0) &&
                            targetNodeId.Contains(".Faceplate", StringComparison.OrdinalIgnoreCase))
                        {
                            Console.WriteLine($"[FORCE] Tentando forçar expansão do Faceplate: {targetNodeId}");
                            children = await GetOpcUaNodeHierarchyAsync(session, targetNodeId, depth: 2, probeVariables, token);
                            Console.WriteLine(children != null && children.Any()
                                ? $"[FORCE] Sucesso! {children.Count} filhos retornados."
                                : "[FORCE] Falhou: nenhum filho retornado.");
                        }

                        if (children == null)
                            return new BrowseEnvelope { Error = "ConnectionLost" };

                        if (children.Count == 0)
                            return new BrowseEnvelope { Children = new List<OpcUaNodeDto>(), IsEmpty = true };

                        // 3) expande Faceplates com segurança
                        Console.WriteLine("[EXPAND] Expandindo Faceplates recursivamente (se houver)...");
                        ExpandirFaceplatesRecursivo(session, children, token);

                        // 4) deep clone
                        var responseNodes = DeepCloneOpcUaNodes(children);

                        // 5) equipamento + Selected se "tabela"
                        string? equipamento = null;
                        if (!string.IsNullOrWhiteSpace(tabela) && _tagsLookup != null && _histConn != null)
                        {
                            var connStr = _histConn.GetCurrentHistorianConnectionString() ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(connStr))
                            {
                                // Resolve o nome da tabela em forma válida pra FROM
                                var resolved = await ResolveTableRegclassAsync(connStr, tabela.Trim(), token);
                                debugResolvedTable = resolved;

                                if (!string.IsNullOrWhiteSpace(resolved))
                                {
                                    // 5.1 primeira tag “Tag selecionada %” (para 'equipamento')
                                    debugPrimeiraTag = await TryGetFirstSelectedTagRobustaAsync(connStr, resolved!, token);
                                    if (!string.IsNullOrWhiteSpace(debugPrimeiraTag))
                                        equipamento = ExtrairEquipamentoDeTag(debugPrimeiraTag!);

                                    // 5.2 marca Selected
                                    debugMarkedCount = await MarcarTagsSelecionadasRobustoAsync(responseNodes, connStr, resolved!, token);
                                }
                                else
                                {
                                    Console.WriteLine($"[SQL] Não foi possível resolver a tabela '{tabela}'.");
                                }
                            }
                        }

                        return new BrowseEnvelope
                        {
                            Children = responseNodes,
                            Equipamento = equipamento
                        };
                    },
                    ct);

                if (result is null)
                {
                    return StatusCode((int)HttpStatusCode.ServiceUnavailable, ApiError(
                        503, "RuntimeSessionMissing",
                        "Sessão do runtime não encontrada (possível reconexão em andamento). Tente novamente."));
                }

                if (result.Error != null)
                {
                    return StatusCode((int)HttpStatusCode.ServiceUnavailable, ApiError(
                        503, "ConnectionLost", "Falha na busca por perda de conexão com o CLP. Tente novamente."));
                }

                if (result.IsEmpty)
                {
                    return NotFound(new
                    {
                        status = 404,
                        message = $"Nenhum filho encontrado para o NodeId: {targetNodeId}.",
                        clp = new { nickname, url }
                    });
                }

                // payload normal
                var okPayload = new
                {
                    status = 200,
                    message = "Primeira camada obtida com sucesso.",
                    mode = "runtime-session",
                    nodeId = targetNodeId,
                    clp = new { nickname, url },
                    equipamento = result.Equipamento,
                    count = result.Children?.Count ?? 0,
                    children = result.Children
                };

                if (!debug)
                    return Ok(okPayload);

                // payload com debug
                return Ok(new
                {
                    okPayload.status,
                    okPayload.message,
                    okPayload.mode,
                    okPayload.nodeId,
                    okPayload.clp,
                    okPayload.equipamento,
                    okPayload.count,
                    okPayload.children,
                    debugInfo = new
                    {
                        tabelaInput = tabela,
                        tabelaResolved = debugResolvedTable,
                        tagsLookup = debugTagsLookupOk,
                        historianProvider = debugHistConnOk,
                        markedCount = debugMarkedCount,
                        primeiraTag = debugPrimeiraTag
                    }
                });
            }
            catch (ServiceResultException srex)
            {
                var (http, code, hint) = MapOpcUaError(srex);
                return StatusCode((int)http, ApiError((int)http, code,
                    $"{srex.Message}{(string.IsNullOrWhiteSpace(hint) ? "" : $" | hint: {hint}")}"));
            }
            catch (Exception ex)
            {
                return StatusCode((int)HttpStatusCode.ServiceUnavailable, ApiError(
                    503, "UnexpectedError", ex.Message));
            }
        }

        // ---- ÁRVORE OPC UA (depth 1..N) ------------------------------------------------------
        private static async Task<List<OpcUaNodeDto>> GetOpcUaNodeHierarchyAsync(
            Session session, string parentNodeIdStr, int depth, bool probeVariables, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            if (!TryParseNodeId(parentNodeIdStr, out var parentNodeId))
                throw new ServiceResultException(UaStatus.BadNodeIdInvalid);

            var firstLayer = await BrowseLayerAsync(session, parentNodeId!, probeVariables, ct);

            if (depth <= 1 || firstLayer.Count == 0)
                return firstLayer;

            foreach (var n in firstLayer)
            {
                ct.ThrowIfCancellationRequested();
                if (!string.Equals(n.NodeClass, nameof(NodeClass.Object), StringComparison.Ordinal))
                    continue;

                if (TryParseNodeId(n.NodeId, out var childId))
                {
                    var sub = await BrowseLayerAsync(session, childId!, probeVariables, ct);
                    n.Children = sub;
                    n.HasChildren = sub.Count > 0;
                }
            }

            return firstLayer;
        }

        private static async Task<List<OpcUaNodeDto>> BrowseLayerAsync(
            Session session, NodeId parent, bool probeVariables, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            var browser = new Browser(session)
            {
                BrowseDirection = BrowseDirection.Forward,
                ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
                IncludeSubtypes = true,
                NodeClassMask = (int)(NodeClass.Object | NodeClass.Variable),
                ContinueUntilDone = true
            };

            ReferenceDescriptionCollection refs = browser.Browse(parent) ?? new ReferenceDescriptionCollection();

            var list = new List<OpcUaNodeDto>(refs.Count);
            foreach (var r in refs)
            {
                ct.ThrowIfCancellationRequested();

                var nid = ExpandedNodeId.ToNodeId(r.NodeId, session.NamespaceUris);
                var nodeClassName = r.NodeClass.ToString();
                bool hasChildren = r.NodeClass == NodeClass.Object;

                if (probeVariables && !hasChildren && r.NodeClass == NodeClass.Variable && nid != null)
                {
                    try
                    {
                        var minor = new Browser(session)
                        {
                            BrowseDirection = BrowseDirection.Forward,
                            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
                            IncludeSubtypes = true,
                            NodeClassMask = (int)(NodeClass.Object | NodeClass.Variable),
                            ContinueUntilDone = false
                        };
                        var sub = minor.Browse(nid);
                        hasChildren = (sub != null && sub.Count > 0);
                    }
                    catch
                    {
                        // ignore
                    }
                }

                list.Add(new OpcUaNodeDto
                {
                    NodeId = nid?.ToString() ?? r.NodeId?.ToString() ?? "",
                    BrowseName = r.BrowseName?.ToString() ?? "",
                    DisplayName = r.DisplayName?.Text ?? "",
                    NodeClass = nodeClassName,
                    HasChildren = hasChildren,
                    Selected = false,
                    Children = new List<OpcUaNodeDto>()
                });
            }

            return await Task.FromResult(list);
        }

        // ---- Expansão segura para Faceplates -------------------------------------------------
        private static void ExpandirFaceplatesRecursivo(
            Session session, List<OpcUaNodeDto> nodes, CancellationToken ct, HashSet<string>? visitados = null)
        {
            visitados ??= new HashSet<string>(StringComparer.Ordinal);

            foreach (var node in nodes)
            {
                if (string.IsNullOrWhiteSpace(node.NodeId))
                    continue;

                if (visitados.Contains(node.NodeId))
                    continue;

                visitados.Add(node.NodeId);

                bool isFaceplate =
                    (!string.IsNullOrWhiteSpace(node.DisplayName) &&
                     node.DisplayName.Contains("Faceplate", StringComparison.OrdinalIgnoreCase))
                    || node.NodeId.Contains(".Faceplate", StringComparison.OrdinalIgnoreCase)
                    || node.NodeId.Contains("\"Faceplate\"", StringComparison.Ordinal);

                bool deveExpandir = isFaceplate && (node.Children == null || node.Children.Count == 0);

                if (deveExpandir)
                {
                    Console.WriteLine($"[EXPANDINDO] Forçando leitura de filhos do '{node.DisplayName}'...");
                    if (TryParseNodeId(node.NodeId, out var nid))
                    {
                        var sub = BrowseLayerAsync(session, nid!, probeVariables: false, ct).GetAwaiter().GetResult();
                        if (sub != null && sub.Count > 0)
                        {
                            node.Children = sub;
                            node.HasChildren = true;
                            Console.WriteLine($"[INFO] {sub.Count} filhos adicionados ao {node.DisplayName}");
                        }
                    }
                }

                if (!isFaceplate && node.Children != null && node.Children.Any())
                {
                    ExpandirFaceplatesRecursivo(session, node.Children, ct, visitados);
                }
            }
        }

        // Substitua TODO o método ResolveTableRegclassAsync por este:

        private static async Task<string?> ResolveTableRegclassAsync(string connectionString, string tableInput, CancellationToken ct)
        {
            var candidates = new[]
            {
        tableInput,                          // SECADOR
        $"\"{tableInput}\"",                 // "SECADOR"
        $"public.{tableInput}",              // public.SECADOR
        $"public.\"{tableInput}\"",          // public."SECADOR"
        tableInput.ToLowerInvariant(),       // secador
        $"public.{tableInput.ToLowerInvariant()}" // public.secador
    };

            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(ct);

            foreach (var cand in candidates.Distinct(StringComparer.Ordinal))
            {
                // 1) resolve para OID (regclass) e já CAST para text
                await using (var cmd = new NpgsqlCommand("SELECT to_regclass(@id)::text;", conn))
                {
                    cmd.Parameters.AddWithValue("id", cand);
                    var regText = await cmd.ExecuteScalarAsync(ct) as string;
                    if (string.IsNullOrWhiteSpace(regText))
                        continue; // não existe

                    // 2) A partir do OID/text, geramos o identificador QUOTED correto (schema + tabela)
                    //    Ex.: se a tabela tiver maiúsculas/espaços, isso garante "Schema"."MinhaTabela"
                    await using var fmt = new NpgsqlCommand(@"
                SELECT format('%I.%I', n.nspname, c.relname)
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE c.oid = to_regclass(@id);", conn);

                    fmt.Parameters.AddWithValue("id", regText); // pode passar o mesmo texto
                    var quoted = await fmt.ExecuteScalarAsync(ct) as string;

                    if (!string.IsNullOrWhiteSpace(quoted))
                        return quoted; // ex.: public.secador  ou  public.""SECADOR""
                }
            }

            return null;
        }


        // ---- Marcações “Tag selecionada %” (robustas à variação de nome) ---------------------
        private static async Task<int> MarcarTagsSelecionadasRobustoAsync(
            List<OpcUaNodeDto> nodes, string connectionString, string resolvedTable, CancellationToken ct)
        {
            var byNodeId = new HashSet<string>(StringComparer.Ordinal);
            var byDisplay = new HashSet<string>(StringComparer.Ordinal);

            var sql = $@"
SELECT tag, tag_d
FROM {resolvedTable}
WHERE equipamento ILIKE 'Tag selecionada %';
";

            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(ct);
            await using (var cmd = new NpgsqlCommand(sql, conn))
            await using (var rdr = await cmd.ExecuteReaderAsync(ct))
            {
                while (await rdr.ReadAsync(ct))
                {
                    if (!rdr.IsDBNull(0))
                        byNodeId.Add(NormalizeNodeIdForMatch(rdr.GetString(0)));
                    if (!rdr.IsDBNull(1))
                    {
                        var d = rdr.GetString(1);
                        if (!string.IsNullOrWhiteSpace(d))
                            byDisplay.Add(d);
                    }
                }
            }

            int before = CountSelected(nodes);
            MarkSelectedRecursive(nodes, byNodeId, byDisplay);
            int after = CountSelected(nodes);
            return after - before;

            static int CountSelected(IEnumerable<OpcUaNodeDto> list)
            {
                int c = 0;
                foreach (var n in list)
                {
                    if (n.Selected) c++;
                    if (n.Children != null && n.Children.Count > 0)
                        c += CountSelected(n.Children);
                }
                return c;
            }
        }

        private static async Task<string?> TryGetFirstSelectedTagRobustaAsync(
            string connectionString, string resolvedTable, CancellationToken ct)
        {
            var sql = $@"
SELECT tag
FROM {resolvedTable}
WHERE equipamento ILIKE 'Tag selecionada %'
ORDER BY tag NULLS LAST
LIMIT 1;
";
            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand(sql, conn);
            var obj = await cmd.ExecuteScalarAsync(ct);
            return obj as string;
        }

        private static void MarkSelectedRecursive(
            IEnumerable<OpcUaNodeDto> nodes,
            HashSet<string> selectedByNodeId,
            HashSet<string> selectedByDisplayName)
        {
            foreach (var n in nodes)
            {
                var idNorm = NormalizeNodeIdForMatch(n.NodeId ?? string.Empty);
                var isById = selectedByNodeId.Contains(idNorm);
                var isByDisp = !string.IsNullOrWhiteSpace(n.DisplayName) &&
                               selectedByDisplayName.Contains(n.DisplayName!);

                n.Selected = isById || isByDisp;

                if (n.Children != null && n.Children.Count > 0)
                    MarkSelectedRecursive(n.Children, selectedByNodeId, selectedByDisplayName);
            }
        }

        private static string NormalizeNodeIdForMatch(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            var t = s.Trim()
                     .Replace(" \".", "\".")
                     .Replace(". \"", ".\"")
                     .Normalize(NormalizationForm.FormC);
            return t;
        }

        private static string? ExtrairEquipamentoDeTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;

            var m = EquipamentoRegex.Match(tag);
            if (m.Success && m.Groups["equip"].Success)
                return m.Groups["equip"].Value;

            int q1 = tag.IndexOf('"');
            if (q1 >= 0)
            {
                int q2 = tag.IndexOf('"', q1 + 1);
                if (q2 > q1 + 1)
                    return tag.Substring(q1 + 1, q2 - q1 - 1);
            }
            return null;
        }

        // ---- Utilidades ----------------------------------------------------------------------
        private static bool TryParseNodeId(string value, out NodeId? nodeId)
        {
            try
            {
                nodeId = NodeId.Parse(value);
                return true;
            }
            catch
            {
                nodeId = null;
                return false;
            }
        }

        private static bool IsSessionUsable(Session? s)
        {
            return s is not null && s.Connected && s.TransportChannel is not null;
        }

        private static (HttpStatusCode http, string code, string hint) MapOpcUaError(ServiceResultException ex)
        {
            var status = ex.StatusCode;

            if (status == UaStatus.BadNotConnected || status == UaStatus.BadSessionIdInvalid || status == UaStatus.BadServerNotConnected)
                return (HttpStatusCode.ServiceUnavailable, "BadNotConnected", "Sessão OPC UA não está conectada (aguarde reconexão do runtime).");

            if (status == UaStatus.BadNodeIdInvalid)
                return (HttpStatusCode.BadRequest, "BadNodeIdInvalid", "Verifique o formato do NodeId.");

            if (status == UaStatus.BadNodeIdUnknown)
                return (HttpStatusCode.NotFound, "BadNodeIdUnknown", "NodeId não encontrado no servidor OPC UA.");

            if (status == UaStatus.BadBrowseNameInvalid)
                return (HttpStatusCode.BadRequest, "BadBrowseNameInvalid", "");

            if (status == UaStatus.BadTooManyOperations || status == UaStatus.BadTimeout)
                return (HttpStatusCode.ServiceUnavailable, "ServerBusyOrTimeout", "Servidor OPC UA ocupado ou timeout.");

            return (HttpStatusCode.ServiceUnavailable, "OpcUaError", "");
        }

        private static object ApiError(int http, string code, string message)
        {
            return new { status = http, errorCode = code, message };
        }

        private static string CanonUrl(string url)
        {
            var u = url?.Trim() ?? "";
            return u.EndsWith("/", StringComparison.Ordinal) ? u : (u + "/");
        }

        private static List<OpcUaNodeDto> DeepCloneOpcUaNodes(List<OpcUaNodeDto> source)
        {
            var list = new List<OpcUaNodeDto>(source.Count);
            foreach (var n in source) list.Add(DeepClone(n));
            return list;

            static OpcUaNodeDto DeepClone(OpcUaNodeDto n)
            {
                return new OpcUaNodeDto
                {
                    NodeId = n.NodeId,
                    BrowseName = n.BrowseName,
                    DisplayName = n.DisplayName,
                    NodeClass = n.NodeClass,
                    HasChildren = n.HasChildren,
                    Selected = n.Selected,
                    Children = n.Children != null && n.Children.Count > 0
                        ? n.Children.Select(DeepClone).ToList()
                        : new List<OpcUaNodeDto>()
                };
            }
        }

        // ---- DTOs ---------------------------------------------------------------------------
        private sealed class BrowseEnvelope
        {
            public List<OpcUaNodeDto>? Children { get; set; }
            public string? Equipamento { get; set; }
            public bool IsEmpty { get; set; }
            public string? Error { get; set; }
        }

        public sealed class OpcUaNodeDto
        {
            public string NodeId { get; set; } = "";
            public string BrowseName { get; set; } = "";
            public string DisplayName { get; set; } = "";
            public string NodeClass { get; set; } = "";
            public bool HasChildren { get; set; }
            public bool Selected { get; set; }
            public List<OpcUaNodeDto> Children { get; set; } = new();
        }
    }
}
