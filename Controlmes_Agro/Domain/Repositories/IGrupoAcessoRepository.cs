// Domain/Repositories/IGrupoAcessoRepository.cs
using Controlmes_Agro.Domain.Entities.Comum;

namespace Controlmes_Agro.Domain.Repositories
{
    public interface IGrupoAcessoRepository
    {
        Task<(IReadOnlyList<GrupoAcesso> Items, int Total)> SearchAsync(
            int pageSize, int pageIndex, string? pesquisa, CancellationToken ct = default);

        Task<Dictionary<long, List<string>>> GetPermissoesPorGrupoAsync(
            IEnumerable<long> idsGrupo, CancellationToken ct = default);
    }
}

