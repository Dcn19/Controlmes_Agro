// Controllers/Comum/EmpresaController.cs
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Controlmes_Agro.Services.Comum;
using Controlmes_Agro.Services.ViewModels.Comum_Empresa;

namespace Controlmes_Agro.Controllers.Comum
{
    [ApiController]
    // atende /api/comum/Empresa ...
    [Route("api/comum/[controller]")]
    // ... e também /api/comum/PerfilEmpresa (compat com o legado)
    [Route("api/comum/PerfilEmpresa")]
    public class EmpresaController : ControllerBase
    {
        private readonly PerfilEmpresaAppService _svc;
        public EmpresaController(PerfilEmpresaAppService svc) => _svc = svc;

        // GET /api/comum/Empresa/get-first  e  /api/comum/PerfilEmpresa/get-first
        [HttpGet, Route("get-first")]
        public async Task<IActionResult> GetFirst(CancellationToken ct)
        {
            try
            {
                var result = await _svc.GetAsync(ct);
                if (result == null)
                    return NotFound("Nenhum perfil de empresa encontrado.");
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    error = "Erro interno ao obter perfil de empresa.",
                    message = ex.Message,
                    inner = ex.InnerException?.Message
                });
            }
        }

        // POST /api/comum/Empresa  e  POST /api/comum/PerfilEmpresa
        [HttpPost]
        public async Task<IActionResult> SaveAsync([FromBody] SetPerfilEmpresaViewModel empresa, CancellationToken ct)
        {
            try
            {
                var saved = await _svc.SaveAsync(empresa, ct);
                if (saved == null)
                    return BadRequest(new { message = "Falha ao gravar perfil da empresa (Nome Fantasia obrigatório)." });

                return Ok(saved);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    error = "Erro interno ao salvar perfil de empresa.",
                    message = ex.Message,
                    inner = ex.InnerException?.Message
                });
            }
        }
    }
}
