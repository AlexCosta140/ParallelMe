using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Notificacoes;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/notificacoes/push/dispositivos")]
public sealed class DispositivosPushController(DispositivosPush dispositivos) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        if (!ObterVinculo(out var usuario, out var sessao))
            return Unauthorized();
        return Ok(await dispositivos.ListarAsync(usuario, sessao, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Registrar(RegistroPush dados, CancellationToken ct)
    {
        if (!ObterVinculo(out var usuario, out var sessao))
            return Unauthorized();
        if (Encoding.UTF8.GetByteCount(dados.Token) > 1024 || dados.Token.Any(char.IsWhiteSpace) || dados.Token.Any(char.IsControl))
            return BadRequest(new { codigo = "TOKEN_PUSH_INVALIDO" });
        var registro = await dispositivos.RegistrarAsync(usuario, sessao, dados.Token, ct);
        return registro is null ? Conflict(new { codigo = "DISPOSITIVO_PUSH_INDISPONIVEL" }) : Ok(registro);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revogar(Guid id, CancellationToken ct)
    {
        if (!ObterVinculo(out var usuario, out var sessao))
            return Unauthorized();
        await dispositivos.RevogarAsync(usuario, sessao, id, ct);
        return NoContent();
    }

    private bool ObterVinculo(out Guid usuario, out Guid sessao)
    {
        var usuarioValido = Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
        return Guid.TryParse(User.FindFirst("sid")?.Value, out sessao) && sessao != Guid.Empty && usuarioValido;
    }

    public sealed record RegistroPush([Required, StringLength(1024)] string Token);
}
