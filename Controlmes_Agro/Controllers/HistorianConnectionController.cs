// Controllers/HistorianConnectionController.cs
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Controlmes_Agro.Services;

namespace Controlmes_Agro.Controllers
{
    [ApiController]
    [Route("api/historian/connection")]
    [Produces("application/json")]
    public sealed class HistorianConnectionController : ControllerBase
    {
        private readonly IHistorianConnectionProvider _provider;

        public HistorianConnectionController(IHistorianConnectionProvider provider)
        {
            _provider = provider;
        }

        // POST /api/historian/connection
        [HttpPost]
        [Consumes("application/json")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Connect([FromBody] HistorianConnectRequest body, CancellationToken ct = default)
        {
            if (body is null || string.IsNullOrWhiteSpace(body.ConnectionString))
                return BadRequest(new { status = 400, message = "Informe 'ConnectionString' no corpo da requisição." });

            // 1) testa antes de aplicar
            var (okTest, errTest) = await TryTestAsync(body.ConnectionString, ct);
            if (!okTest)
            {
                return Ok(new
                {
                    status = 200,
                    ok = false,
                    message = "Falha ao testar a conexão.",
                    error = errTest,
                    connectionString = _provider.GetRedacted() // estado atual
                });
            }

            // 2) aplica no provider; persiste se solicitado
            var (okApply, errApply) = await _provider.TrySetAndTestAsync(body.ConnectionString, body.Persist ?? false, ct);

            var redacted = _provider.GetRedacted();
            return Ok(new
            {
                status = 200,
                ok = okApply,
                message = okApply ? "Conexão aplicada com sucesso." : "Falha ao aplicar a conexão.",
                error = errApply,
                connectionString = redacted
            });
        }

        private static async Task<(bool ok, string? err)> TryTestAsync(string cs, CancellationToken ct)
        {
            try
            {
                await using var conn = new NpgsqlConnection(cs);
                await conn.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT 1;", conn);
                _ = await cmd.ExecuteScalarAsync(ct);
                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public sealed class HistorianConnectRequest
        {
            public string ConnectionString { get; set; } = "";
            public bool? Persist { get; set; } // opcional (default: false)
        }
    }
}
