// Controllers/Comum/UsuarioController.cs
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Controlmes_Agro.Services.Comum;
using Controlmes_Agro.Services.ViewModels.Comum_Usuario;

namespace Controlmes_Agro.Controllers.Comum
{
    [ApiController]
    [Route("api/comum/[controller]")]
    public class UsuarioController : ControllerBase
    {
        private readonly UsuarioAppService _svc;
        public UsuarioController(UsuarioAppService svc) => _svc = svc;

        [HttpPost, Route("validar-acesso")]
        public async Task<IActionResult> ValidarAcessoAsync([FromBody] SetUsuarioAcesso body, CancellationToken ct)
        {
            var res = await _svc.GetByLoginAsync(body, ct);
            if (res is null) return NotFound("retorno nulo"); // espelho fiel do legado
            return Ok(res);
        }
    }
}
