using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;

namespace apiParallelMe.Controllers;

[ApiController]
[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("LoginUsuario")]
[Route("api/usuarios/confirmacao-email")]
public sealed class ConfirmacaoEmailController(IConfirmacaoEmail confirmacao) : ControllerBase
{
    [HttpPost("solicitar")]
    public async Task<IActionResult> Solicitar(SolicitarCodigo dados, CancellationToken ct)
    {
        await confirmacao.SolicitarAsync(dados.Email, ct);
        return Accepted(new CadastrarUsuarioResponse(CadastrarUsuarioResponse.MensagemPadrao));
    }

    [HttpPost]
    public async Task<IActionResult> Confirmar(ConfirmarCodigo dados, CancellationToken ct)
    {
        if (!await confirmacao.ConfirmarAsync(dados.Email, dados.Codigo, ct))
            return BadRequest(new { codigo = "CONFIRMACAO_EMAIL_INVALIDA" });
        return NoContent();
    }

    public sealed class SolicitarCodigo
    {
        [Required, EmailAddress, StringLength(320)]
        public string Email { get; init; } = "";
    }

    public sealed class ConfirmarCodigo
    {
        [Required, EmailAddress, StringLength(320)]
        public string Email { get; init; } = "";

        [Required, RegularExpression("^[0-9]{6}$")]
        public string Codigo { get; init; } = "";
    }
}
