// Infrastructure/Repositories/GrupoAcessoPermissoesRepository.cs
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Controlmes_Agro.Domain.Repositories;

namespace Controlmes_Agro.Infrastructure
{
    public sealed class GrupoAcessoPermissoesRepository : IGrupoAcessoPermissoesRepository
    {
        private readonly CmesDbContext _db;
        public GrupoAcessoPermissoesRepository(CmesDbContext db) => _db = db;

        public Task<List<string>> GetPermissoesAsync(long idGrupoAcesso, CancellationToken ct = default)
        {
            return _db.GruposAcessoPermissoes
                      .Where(p => p.IdGrupoAcesso == idGrupoAcesso)
                      .Select(p => p.NomePermissaoCedida)
                      .ToListAsync(ct);
        }
    }
}
