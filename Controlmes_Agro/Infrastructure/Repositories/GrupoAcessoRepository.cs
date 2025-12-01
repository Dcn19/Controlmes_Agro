// Infrastructure/Repositories/GrupoAcessoRepository.cs
using Controlmes_Agro.Domain.Entities.Comum;
using Controlmes_Agro.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Controlmes_Agro.Infrastructure
{
    public sealed class GrupoAcessoRepository : IGrupoAcessoRepository
    {
        private readonly CmesDbContext _db;
        public GrupoAcessoRepository(CmesDbContext db) => _db = db;

        public async Task<(IReadOnlyList<GrupoAcesso> Items, int Total)> SearchAsync(
            int pageSize, int pageIndex, string? pesquisa, CancellationToken ct = default)
        {
            var q = _db.GruposAcesso.AsQueryable();

            if (!string.IsNullOrWhiteSpace(pesquisa))
            {
                // ILIKE case-insensitive (Npgsql)
                q = q.Where(g => EF.Functions.ILike(g.Nome, $"%{pesquisa}%"));
            }

            var total = await q.CountAsync(ct);

            var items = await q
                .OrderBy(g => g.Nome)
                .Skip(pageIndex * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            return (items, total);
        }

        public async Task<Dictionary<long, List<string>>> GetPermissoesPorGrupoAsync(
            IEnumerable<long> idsGrupo, CancellationToken ct = default)
        {
            var ids = idsGrupo.Distinct().ToList();
            if (ids.Count == 0) return new();

            var pares = await _db.GruposAcessoPermissoes
                                 .Where(p => ids.Contains(p.IdGrupoAcesso))
                                 .Select(p => new { p.IdGrupoAcesso, p.NomePermissaoCedida })
                                 .ToListAsync(ct);

            return pares
                .GroupBy(x => x.IdGrupoAcesso)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.NomePermissaoCedida).OrderBy(s => s).ToList()
                );
        }
    }
}

