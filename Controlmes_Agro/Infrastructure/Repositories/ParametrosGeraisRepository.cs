using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Domain.Entities.Comum;
using Controlmes_Agro.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Controlmes_Agro.Infrastructure
{
    public sealed class ParametrosGeraisRepository : IParametrosGeraisRepository
    {
        private readonly CmesDbContext _db;
        public ParametrosGeraisRepository(CmesDbContext db) => _db = db;

        public Task<List<ParametroGeral>> GetAllByPerfilAsync(long idPerfilEmpresa, CancellationToken ct = default)
            => _db.ParametrosGerais
                  .Where(p => p.IdPerfilEmpresa == idPerfilEmpresa && !p.Inativo)
                  .OrderBy(p => p.Chave)
                  .ToListAsync(ct);

        public async Task DeleteAllByPerfilAsync(long idPerfilEmpresa, CancellationToken ct = default)
        {
            var itens = await _db.ParametrosGerais
                                 .Where(p => p.IdPerfilEmpresa == idPerfilEmpresa)
                                 .ToListAsync(ct);
            _db.ParametrosGerais.RemoveRange(itens);
            await _db.SaveChangesAsync(ct);
        }

        public async Task<ParametroGeral> SaveAsync(ParametroGeral entity, CancellationToken ct = default)
        {
            _db.ParametrosGerais.Add(entity);
            await _db.SaveChangesAsync(ct);
            return entity;
        }
    }
}
