using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;

namespace apiParallelMe.Controllers;

[ApiController]
[Route("api/autenticacao")]
public class AutenticacaoController : ControllerBase
{
    private readonly IAutenticacaoService _autenticacaoService;

    public AutenticacaoController(
        IAutenticacaoService autenticacaoService)
    {
        _autenticacaoService = autenticacaoService;
    }

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("login")]
    [ProducesResponseType(
        typeof(AutenticarUsuarioResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(AutenticarUsuarioResponse),
        StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Autenticar(
        [FromBody] AutenticarUsuarioRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";

        var enderecoIP = HttpContext.Connection
            .RemoteIpAddress?.ToString();

        var userAgent = Request.Headers["User-Agent"].ToString();

        var resultado = await _autenticacaoService.AutenticarAsync(
            request,
            enderecoIP,
            userAgent,
            cancellationToken);

        if (!resultado.Sucesso)
            return Unauthorized(resultado);

        return Ok(resultado);
    }

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("renovar")]
    public async Task<IActionResult> Renovar(
        [FromBody] RenovarTokenRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";

        var resultado = await _autenticacaoService.RenovarAsync(
            request,
            cancellationToken);

        if (!resultado.Sucesso)
            return Unauthorized(resultado);

        return Ok(resultado);
    }

    // Encerra somente a sessão autenticada atual.
    [Authorize(Policy = "LogoutAutenticado")]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> EncerrarSessao(
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";

        var usuarioIdClaim = User.FindFirst("sub")?.Value;
        var sessaoIdClaim = User.FindFirst("sid")?.Value;

        if (!Guid.TryParse(usuarioIdClaim, out var usuarioId) ||
            !Guid.TryParse(sessaoIdClaim, out var sessaoId))
        {
            return Unauthorized();
        }

        await _autenticacaoService.EncerrarSessaoAsync(
            usuarioId,
            sessaoId,
            cancellationToken);

        return Ok(new
        {
            Sucesso = true,
            Codigo = "SESSAO_ENCERRADA",
            Mensagem = "Sessão encerrada com sucesso."
        });
    }

    // Encerra todas as sessões do usuário em todos os dispositivos.
    [Authorize(Policy = "LogoutAutenticado")]
    [HttpPost("logout-todos")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> EncerrarTodasSessoes(
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";

        var usuarioIdClaim = User.FindFirst("sub")?.Value;

        if (!Guid.TryParse(usuarioIdClaim, out var usuarioId))
            return Unauthorized();

        await _autenticacaoService.EncerrarTodasSessoesAsync(
            usuarioId,
            cancellationToken);

        return Ok(new
        {
            Sucesso = true,
            Codigo = "TODAS_SESSOES_ENCERRADAS",
            Mensagem = "Todas as sessões foram encerradas com sucesso."
        });
    }

    // Rotas reservadas para implementação posterior.
    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("recuperar-senha")]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public IActionResult RecuperarSenha() => FuncionalidadePendente();

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("redefinir-senha")]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public IActionResult RedefinirSenha() => FuncionalidadePendente();

    [Authorize]
    [HttpPost("alterar-senha")]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public IActionResult AlterarSenha() => FuncionalidadePendente();

    [Authorize(Policy = "TrocaSenhaObrigatoria")]
    [HttpPost("trocar-senha-obrigatoria")]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public IActionResult TrocarSenhaObrigatoria() => FuncionalidadePendente();

    private IActionResult FuncionalidadePendente()
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";

        return StatusCode(StatusCodes.Status501NotImplemented, new
        {
            Sucesso = false,
            Codigo = "FUNCIONALIDADE_NAO_IMPLEMENTADA",
            Mensagem = "Funcionalidade ainda não implementada."
        });
    }
}
