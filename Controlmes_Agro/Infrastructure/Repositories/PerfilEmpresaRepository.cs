using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Domain.Entities.Comum;
using Controlmes_Agro.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Controlmes_Agro.Infrastructure
{
    public sealed class PerfilEmpresaRepository : IPerfilEmpresaRepository
    {
        private readonly CmesDbContext _db;
        public PerfilEmpresaRepository(CmesDbContext db) => _db = db;

        public Task<PerfilEmpresa?> GetFirstAsync(CancellationToken ct = default)
            => _db.PerfisEmpresa.OrderBy(p => p.Id).FirstOrDefaultAsync(ct);

        public Task<PerfilEmpresa?> GetByCnpjAsync(string cnpj, CancellationToken ct = default)
        {
            var norm = (cnpj ?? "").Trim().ToLower();
            return _db.PerfisEmpresa.FirstOrDefaultAsync(p => p.Cnpj.ToLower() == norm, ct);
        }

        public async Task<PerfilEmpresa> SaveOrUpdateAsync(PerfilEmpresa entity, CancellationToken ct = default)
        {
            if (entity.Id == 0)
                _db.PerfisEmpresa.Add(entity);
            else
                _db.PerfisEmpresa.Update(entity);

            await _db.SaveChangesAsync(ct);
            return entity;
        }
    }
}
