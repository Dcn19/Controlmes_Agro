// Domain/Repositories/IGrupoAcessoPermissoesRepository.cs
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Controlmes_Agro.Domain.Repositories
{
    public interface IGrupoAcessoPermissoesRepository
    {
        Task<List<string>> GetPermissoesAsync(long idGrupoAcesso, CancellationToken ct = default);
    }
}
