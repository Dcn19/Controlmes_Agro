using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Domain.Entities.Comum;

namespace Controlmes_Agro.Domain.Repositories
{
    public interface IPerfilEmpresaRepository
    {
        Task<PerfilEmpresa?> GetFirstAsync(CancellationToken ct = default);
        Task<PerfilEmpresa?> GetByCnpjAsync(string cnpj, CancellationToken ct = default);

        Task<PerfilEmpresa> SaveOrUpdateAsync(PerfilEmpresa entity, CancellationToken ct = default);
    }
}
