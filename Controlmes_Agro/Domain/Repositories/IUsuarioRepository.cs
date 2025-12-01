// Domain/Repositories/IUsuarioRepository.cs
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Domain.Entities.Comum;

namespace Controlmes_Agro.Domain.Repositories
{
    public interface IUsuarioRepository
    {
        Task<Usuario?> FindByLoginAsync(string login, CancellationToken ct = default);
    }
}

