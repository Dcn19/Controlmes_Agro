// Infrastructure/Repositories/UsuarioRepository.cs
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Controlmes_Agro.Domain.Entities.Comum;
using Controlmes_Agro.Domain.Repositories;

namespace Controlmes_Agro.Infrastructure
{
    public sealed class UsuarioRepository : IUsuarioRepository
    {
        private readonly CmesDbContext _db;
        public UsuarioRepository(CmesDbContext db) => _db = db;

        public Task<Usuario?> FindByLoginAsync(string login, CancellationToken ct = default)
        {
            var normalized = login.ToLower();
            return _db.Usuarios
                      .Include(u => u.GrupoAcesso)
                      .FirstOrDefaultAsync(u => u.Login.ToLower() == normalized, ct);
        }
    }
}

