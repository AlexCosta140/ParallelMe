using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Usuarios;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("LoginUsuario")]
[Route("api/usuarios/me/email")]
public sealed class AlteracaoEmailController(IAlteracaoEmail alteracao) : ControllerBase
{
    [HttpPost("solicitar")]
    public async Task<IActionResult> Solicitar(SolicitarAlteracaoEmail dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();
        if (!await alteracao.SolicitarAsync(usuario, sessao, dados.NovoEmail, dados.SenhaAtual, ct))
            return Unauthorized(new { codigo = "REAUTENTICACAO_FALHOU" });

        return Accepted();
    }

    [HttpPost("confirmar")]
    public async Task<IActionResult> Confirmar(ConfirmarAlteracaoEmail dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();

        return await alteracao.ConfirmarAsync(usuario, sessao, dados.NovoEmail, dados.SenhaAtual, dados.Codigo, ct) switch
        {
            true => NoContent(),
            false => BadRequest(new { codigo = "ALTERACAO_EMAIL_INVALIDA" }),
            null => Unauthorized(new { codigo = "REAUTENTICACAO_FALHOU" })
        };
    }

    private bool Identificar(out Guid usuario, out Guid sessao)
    {
        var usuarioValido = Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
        var sessaoValida = Guid.TryParse(User.FindFirst("sid")?.Value, out sessao) && sessao != Guid.Empty;
        return usuarioValido && sessaoValida;
    }

    public class SolicitarAlteracaoEmail
    {
        [Required, EmailAddress, StringLength(320)]
        public string NovoEmail { get; init; } = "";

        [Required, StringLength(1024)]
        public string SenhaAtual { get; init; } = "";
    }

    public sealed class ConfirmarAlteracaoEmail : SolicitarAlteracaoEmail
    {
        [Required, RegularExpression("^[0-9]{6}$")]
        public string Codigo { get; init; } = "";
    }
}
