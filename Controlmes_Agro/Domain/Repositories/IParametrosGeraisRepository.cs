using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Domain.Entities.Comum;

namespace Controlmes_Agro.Domain.Repositories
{
    public interface IParametrosGeraisRepository
    {
        Task<List<ParametroGeral>> GetAllByPerfilAsync(long idPerfilEmpresa, CancellationToken ct = default);

        Task DeleteAllByPerfilAsync(long idPerfilEmpresa, CancellationToken ct = default);
        Task<ParametroGeral> SaveAsync(ParametroGeral entity, CancellationToken ct = default);
    }
}
