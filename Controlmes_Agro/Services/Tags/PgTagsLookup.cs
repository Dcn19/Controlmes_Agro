// Services/Tags/PgTagsLookup.cs
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace Controlmes_Agro.Services.Tags
{
    public interface ITagsLookup
    {
        /// <summary>
        /// Retorna a primeira tag da tabela cujo equipamento ILIKE 'Tag selecionada %' (ou null).
        /// </summary>
        Task<string?> TryGetFirstSelectedTagAsync(string tableName, string connectionString, CancellationToken ct);
    }

    /// <summary>
    /// Implementação Postgres de ITagsLookup.
    /// </summary>
    public sealed class PgTagsLookup : ITagsLookup
    {
        public async Task<string?> TryGetFirstSelectedTagAsync(string tableName, string connectionString, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(connectionString))
                return null;

            // Aspas duplas para respeitar casing do nome da tabela
            var quoted = $"\"{tableName.Trim()}\"";

            // Busca a PRIMEIRA ocorrência de “Tag selecionada %”.
            // Preferimos a coluna 'tag' (NodeId completo). Se vier nulo, ainda assim devolvemos null.
            var sql = $@"
SELECT tag
FROM {quoted}
WHERE equipamento ILIKE 'Tag selecionada %'
ORDER BY tag NULLS LAST
LIMIT 1;";

            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = new NpgsqlCommand(sql, conn);
            var result = await cmd.ExecuteScalarAsync(ct);

            if (result is string s && !string.IsNullOrWhiteSpace(s))
                return s;

            return null;
        }
    }
}
