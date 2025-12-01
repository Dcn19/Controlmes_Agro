// Services/JsonClpRegistry.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Controlmes_Agro.OpcUa
{
    public interface IClpRegistry
    {
        Task<IReadOnlyList<ClpRegistryEntry>> GetAllAsync(CancellationToken ct = default);
        Task AddOrUpdateAsync(ClpRegistryEntry entry, CancellationToken ct = default);
        Task RemoveAsync(string id, CancellationToken ct = default);
    }

    public sealed class ClpRegistryEntry
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("securityPolicy")] public string? SecurityPolicy { get; set; }
        [JsonPropertyName("securityMode")] public string? SecurityMode { get; set; }
        [JsonPropertyName("auth")] public string? Auth { get; set; }
        [JsonPropertyName("serverAppUri")] public string? ServerAppUri { get; set; }
        [JsonPropertyName("serverProductUri")] public string? ServerProductUri { get; set; }
        [JsonPropertyName("lastSuccessUtc")] public DateTime? LastSuccessUtc { get; set; }
        [JsonPropertyName("disabled")] public bool Disabled { get; set; }

        // NOVO: apelido opcional para o CLP
        [JsonPropertyName("nickname")] public string? Nickname { get; set; }
    }

    internal sealed class ClpRegistryFile
    {
        [JsonPropertyName("version")] public int Version { get; set; } = 1;
        [JsonPropertyName("items")] public List<ClpRegistryEntry> Items { get; set; } = new();
    }

    public sealed class JsonClpRegistry : IClpRegistry
    {
        private readonly string _path;
        private readonly string _bakPath;
        private readonly JsonSerializerOptions _jsonOpts;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private ClpRegistryFile _state = new();

        public JsonClpRegistry(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            _bakPath = Path.ChangeExtension(_path, ".json.bak");

            _jsonOpts = new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };

            Load();
        }

        public async Task<IReadOnlyList<ClpRegistryEntry>> GetAllAsync(CancellationToken ct = default)
        {
            await _lock.WaitAsync(ct);
            try
            {
                // retorna uma cópia independente
                return _state.Items.Select(Clone).ToList();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task AddOrUpdateAsync(ClpRegistryEntry entry, CancellationToken ct = default)
        {
            if (entry is null) throw new ArgumentNullException(nameof(entry));

            await _lock.WaitAsync(ct);
            try
            {
                Canon(entry);

                // Regra: Id SEMPRE = Url canônica
                var url = entry.Url ?? "";
                var id = entry.Id;

                // Encontra todos os registros dessa URL (dedup por URL)
                var sameUrl = _state.Items
                    .Where(i => string.Equals(Canon(i.Url), url, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // Se já existe um "principal" (Id == Url), atualiza esse; senão procure por Id; senão insere
                var principal = sameUrl.FirstOrDefault(i => string.Equals(i.Id, url, StringComparison.OrdinalIgnoreCase));

                if (principal != null)
                {
                    // Atualiza campos do principal (preserva metadados quando src for null)
                    Copy(entry, principal);
                }
                else
                {
                    // Tenta por Id exato
                    var byId = _state.Items.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (byId != null)
                    {
                        Copy(entry, byId);

                        // se Id != Url, renomeia: remove e reinsere com Id=Url (principal)
                        if (!string.Equals(byId.Id, url, StringComparison.OrdinalIgnoreCase))
                        {
                            _state.Items.Remove(byId);
                            var renamed = Clone(byId);
                            renamed.Id = url;
                            renamed.Url = url;
                            _state.Items.Add(renamed);
                        }
                    }
                    else
                    {
                        // novo
                        _state.Items.Add(Clone(entry));
                    }
                }

                // Dedup por URL: define um "principal" e marca os demais como Disabled=true
                var group = _state.Items
                    .Where(i => string.Equals(Canon(i.Url), url, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var keep = group.FirstOrDefault(i => string.Equals(i.Id, url, StringComparison.OrdinalIgnoreCase))
                           ?? group.First();

                // Garante principal com Id=Url
                keep.Id = url;
                keep.Url = url;

                foreach (var e in group)
                {
                    if (!ReferenceEquals(e, keep))
                        e.Disabled = true;
                }

                Save();
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task RemoveAsync(string id, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(id)) return;

            await _lock.WaitAsync(ct);
            try
            {
                // Se for URL, canoniza para bater com a chave; senão, apenas trim
                var key = id.Contains("://", StringComparison.Ordinal) ? Canon(id) : id.Trim();

                var idx = _state.Items.FindIndex(i => string.Equals(i.Id, key, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    _state.Items.RemoveAt(idx);
                    Save();
                }
            }
            finally
            {
                _lock.Release();
            }
        }

        // ================= helpers =================

        private void Load()
        {
            if (!File.Exists(_path))
            {
                Save(); // cria vazio
                return;
            }

            try
            {
                var json = File.ReadAllText(_path);
                var file = JsonSerializer.Deserialize<ClpRegistryFile>(json, _jsonOpts) ?? new ClpRegistryFile();

                // normaliza tudo ao carregar
                foreach (var it in file.Items)
                    Canon(it);

                _state = file;
            }
            catch
            {
                // backup e recomeça limpo
                try { File.Copy(_path, _bakPath, overwrite: true); } catch { /* ignore */ }
                _state = new ClpRegistryFile();
                Save();
            }
        }

        private void Save()
        {
            // backup simples
            try
            {
                if (File.Exists(_path))
                    File.Copy(_path, _bakPath, overwrite: true);
            }
            catch { /* ignore */ }

            var json = JsonSerializer.Serialize(_state, _jsonOpts);
            File.WriteAllText(_path, json);
        }

        private static void Canon(ClpRegistryEntry e)
        {
            if (e.Url != null) e.Url = Canon(e.Url);
            if (!string.IsNullOrWhiteSpace(e.Url))
                e.Id = Canon(e.Url); // chave = URL canônica
            else if (!string.IsNullOrWhiteSpace(e.Id))
                e.Id = e.Id.Trim();

            // Nickname: normaliza strings vazias para null
            if (string.IsNullOrWhiteSpace(e.Nickname))
                e.Nickname = null;
        }

        private static string Canon(string? url)
        {
            var u = (url ?? string.Empty).Trim();
            return u.EndsWith("/", StringComparison.Ordinal) ? u : u + "/";
        }

        private static ClpRegistryEntry Clone(ClpRegistryEntry e) => new()
        {
            Id = e.Id,
            Url = e.Url,
            SecurityPolicy = e.SecurityPolicy,
            SecurityMode = e.SecurityMode,
            Auth = e.Auth,
            ServerAppUri = e.ServerAppUri,
            ServerProductUri = e.ServerProductUri,
            LastSuccessUtc = e.LastSuccessUtc,
            Disabled = e.Disabled,
            Nickname = e.Nickname
        };

        /// <summary>
        /// Copia campos de src para dst. Para metadados opcionais, **não** sobrescreve com null.
        /// Id/Url/Disabled SEMPRE são copiados (pois fazem parte do controle).
        /// </summary>
        private static void Copy(ClpRegistryEntry src, ClpRegistryEntry dst)
        {
            // campos de controle
            dst.Id = src.Id;
            dst.Url = src.Url;
            dst.Disabled = src.Disabled;

            // metadados: só atualiza quando veio algum valor
            if (!string.IsNullOrWhiteSpace(src.SecurityPolicy)) dst.SecurityPolicy = src.SecurityPolicy;
            if (!string.IsNullOrWhiteSpace(src.SecurityMode)) dst.SecurityMode = src.SecurityMode;
            if (!string.IsNullOrWhiteSpace(src.Auth)) dst.Auth = src.Auth;
            if (!string.IsNullOrWhiteSpace(src.ServerAppUri)) dst.ServerAppUri = src.ServerAppUri;
            if (!string.IsNullOrWhiteSpace(src.ServerProductUri)) dst.ServerProductUri = src.ServerProductUri;
            if (src.LastSuccessUtc.HasValue) dst.LastSuccessUtc = src.LastSuccessUtc;

            // nickname: só atualiza se fornecido (não sobrescreve com null)
            if (src.Nickname != null)
                dst.Nickname = string.IsNullOrWhiteSpace(src.Nickname) ? null : src.Nickname.Trim();
        }
    }
}
