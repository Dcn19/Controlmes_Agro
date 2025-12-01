// Services/Comum/GrupoAcessoAppService.cs
using Controlmes_Agro.Domain.Repositories;
using Controlmes_Agro.Services.ViewModels;
using Controlmes_Agro.Services.ViewModels.Comum_GrupoAcesso;

namespace Controlmes_Agro.Services.Comum
{
    public class GrupoAcessoAppService
    {
        private readonly IGrupoAcessoRepository _repo;

        public GrupoAcessoAppService(IGrupoAcessoRepository repo)
        {
            _repo = repo;
        }

        public async Task<ListagemResponseResult<GetGrupoAcesso>> GetAllAsync(
            int pageSize, int pageIndex, string? pesquisa, CancellationToken ct = default)
        {
            if (pageSize <= 0) pageSize = 10;
            if (pageIndex < 0) pageIndex = 0;

            var (items, total) = await _repo.SearchAsync(pageSize, pageIndex, pesquisa, ct);

            // carrega permissões só dos itens da página
            var mapaPerms = await _repo.GetPermissoesPorGrupoAsync(items.Select(i => i.Id), ct);

            var data = items.Select(i => new GetGrupoAcesso
            {
                Id = i.Id,
                Nome = i.Nome,
                Permissoes = mapaPerms.TryGetValue(i.Id, out var list) ? list : new List<string>()
            }).ToList();

            return new ListagemResponseResult<GetGrupoAcesso>
            {
                TotalItems = total,
                PageSize = pageSize,
                PageIndex = pageIndex,
                Data = data
            };
        }
    }
}

