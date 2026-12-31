using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Services.Seguranca;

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
    [HttpPost("login/segundo-fator")]
    public Task<IActionResult> AutenticarComSegundoFator(LoginSegundoFator request, CancellationToken ct)
        => Autenticar(new(request.Email, request.Senha, request.Codigo), ct);

    public sealed record LoginSegundoFator([Required, StringLength(320)] string Email,
        [Required, StringLength(128)] string Senha, [Required, RegularExpression("^(?:[0-9]{6}|[0-9a-fA-F]{32})$")] string Codigo);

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

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("recuperar-senha")]
    public async Task<IActionResult> RecuperarSenha([FromBody] RecuperarSenhaRequest dados,
        [FromServices] IRecuperacaoSenha recuperacao, CancellationToken ct)
    {
        Response.Headers["Cache-Control"] = "no-store";
        var ip = HttpContext.Connection.RemoteIpAddress;
        await recuperacao.SolicitarAsync(dados.Email, ip?.ToString() ?? "", ct);
        return Accepted(new { mensagem = "Se a conta puder ser recuperada, você receberá as instruções por e-mail." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("redefinir-senha")]
    public async Task<IActionResult> RedefinirSenha([FromBody] RedefinirSenhaRequest dados,
        [FromServices] IRecuperacaoSenha recuperacao, CancellationToken ct)
    {
        Response.Headers["Cache-Control"] = "no-store";
        return await recuperacao.RedefinirAsync(dados.Token, dados.NovaSenha, ct)
            ? NoContent()
            : BadRequest(new { codigo = "RECUPERACAO_SENHA_INVALIDA" });
    }

    [Authorize]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("alterar-senha")]
    public Task<IActionResult> AlterarSenha(
        [FromBody] AlterarSenhaRequest request,
        [FromServices] AlteracaoSenhaService servico,
        CancellationToken ct) => ExecutarAlteracao(request, servico, false, ct);

    [Authorize(Policy = "TrocaSenhaObrigatoria")]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("trocar-senha-obrigatoria")]
    public Task<IActionResult> TrocarSenhaObrigatoria(
        [FromBody] AlterarSenhaRequest request,
        [FromServices] AlteracaoSenhaService servico,
        CancellationToken ct) => ExecutarAlteracao(request, servico, true, ct);

    private async Task<IActionResult> ExecutarAlteracao(
        AlterarSenhaRequest request, AlteracaoSenhaService servico, bool obrigatoria, CancellationToken ct)
    {
        Response.Headers["Cache-Control"] = "no-store";

        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuarioId) ||
            !Guid.TryParse(User.FindFirst("sid")?.Value, out var sessaoId) ||
            usuarioId == Guid.Empty || sessaoId == Guid.Empty)
            return Unauthorized();
        if (!await servico.AlterarAsync(usuarioId, sessaoId, obrigatoria, request.SenhaAtual, request.NovaSenha, ct))
            return Unauthorized(new { codigo = "REAUTENTICACAO_FALHOU" });

        return NoContent();
    }

}
