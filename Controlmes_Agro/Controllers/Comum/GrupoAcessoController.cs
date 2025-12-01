// Controllers/Comum/GrupoAcessoController.cs
using Microsoft.AspNetCore.Mvc;
using Controlmes_Agro.Services.Comum;

namespace Controlmes_Agro.Controllers.Comum
{
    [ApiController]
    [Route("api/comum/[controller]")]
    public class GrupoAcessoController : ControllerBase
    {
        private readonly GrupoAcessoAppService _grupoAcessoAppService;

        public GrupoAcessoController(GrupoAcessoAppService grupoAcessoAppService)
        {
            _grupoAcessoAppService = grupoAcessoAppService;
        }

        // GET /api/comum/GrupoAcesso/getAll?pageSize=10&pageIndex=0&pesquisa=...
        [HttpGet("getAll")]
        public async Task<IActionResult> GetAllAsync(
            [FromQuery] int pageSize = 10,
            [FromQuery] int pageIndex = 0,
            [FromQuery] string? pesquisa = "",
            CancellationToken ct = default)
        {
            var result = await _grupoAcessoAppService.GetAllAsync(pageSize, pageIndex, pesquisa, ct);
            return Ok(result);
        }
    }
}
