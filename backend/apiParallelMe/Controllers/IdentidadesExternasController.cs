using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Infrastructure.Repositories.Seguranca;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(32768)]
[Route("api/autenticacao/identidades")]
public sealed class IdentidadesExternasController(IdentidadesExternas identidades) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("provedores")]
    public IActionResult Provedores() => Ok(new
    {
        google = identidades.Disponivel(ProvedorExterno.Google),
        apple = identidades.Disponivel(ProvedorExterno.Apple)
    });

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("login/{provedor}/desafio")]
    public async Task<IActionResult> DesafioLogin(string provedor, CancellationToken ct)
        => TentarProvedor(provedor, out var p) ? Ok(await identidades.CriarDesafioAsync(p, null, null, ct)) : NotFound();

    [AllowAnonymous]
    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("login/{provedor}")]
    public async Task<IActionResult> Entrar(string provedor, LoginExterno dados, CancellationToken ct)
    {
        if (!TentarProvedor(provedor, out var p))
            return NotFound();
        var resposta = await identidades.EntrarAsync(p, dados.DesafioId, dados.IdToken, dados.SegundoFator,
            HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString(), ct);
        return resposta.Sucesso ? Ok(resposta) : Unauthorized(resposta);
    }

    [AllowAnonymous]
    [EnableRateLimiting("CadastroUsuario")]
    [RequestSizeLimit(65536)]
    [HttpPost("cadastro/{provedor}")]
    public async Task<IActionResult> Cadastrar(string provedor, CadastroExterno dados,
        [FromServices] CadastroUsuarioService cadastro, CancellationToken ct)
    {
        if (!TentarProvedor(provedor, out var p))
            return NotFound();

        var estado = await identidades.CadastrarAsync(p, dados.DesafioId, dados.IdToken, dados.Cadastro, cadastro, ct);
        return estado is EstadoVinculo.Sucesso or EstadoVinculo.Conflito
            ? Accepted(new CadastrarUsuarioResponse(CadastrarUsuarioResponse.MensagemPadrao))
            : Unauthorized(new { codigo = "AUTENTICACAO_INVALIDA" });
    }

    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
        => Identificar(out var usuario, out _) ? Ok(await identidades.ListarAsync(usuario, ct)) : Unauthorized();

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out _))
            return Unauthorized();
        var identidade = await identidades.ObterAsync(usuario, id, ct);
        return identidade is null ? NotFound() : Ok(identidade);
    }

    [HttpGet("historico")]
    public async Task<IActionResult> Historico([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario, out _) ? Ok(await identidades.HistoricoAsync(usuario, pagina, ct)) : Unauthorized();

    [EnableRateLimiting("LoginUsuario")]
    [HttpPost("vinculos/{provedor}/desafio")]
    public async Task<IActionResult> DesafioVinculo(string provedor, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();
        return TentarProvedor(provedor, out var p)
            ? Ok(await identidades.CriarDesafioAsync(p, usuario, sessao, ct)) : NotFound();
    }

    [EnableRateLimiting("ReautenticacaoSensivel")]
    [HttpPost("vinculos/{provedor}")]
    public async Task<IActionResult> Vincular(string provedor, ConfirmarVinculo dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();
        if (!TentarProvedor(provedor, out var p))
            return NotFound();
        return Responder(await identidades.VincularAsync(usuario, sessao, p, dados.DesafioId, dados.IdToken, dados.Senha, ct));
    }

    [HttpDelete("desafios/{id:guid}")]
    public async Task<IActionResult> Cancelar(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();
        await identidades.CancelarDesafioAsync(usuario, sessao, id, ct);
        return NoContent();
    }

    [EnableRateLimiting("ReautenticacaoSensivel")]
    [HttpPost("{id:guid}/desvinculacao")]
    public async Task<IActionResult> Desvincular(Guid id, ConfirmarSenha dados, CancellationToken ct)
        => Identificar(out var usuario, out var sessao)
            ? Responder(await identidades.DesvincularAsync(usuario, sessao, id, dados.Senha, ct)) : Unauthorized();

    private IActionResult Responder(EstadoVinculo estado) => estado switch
    {
        EstadoVinculo.Sucesso => NoContent(),
        EstadoVinculo.Ausente => NotFound(),
        EstadoVinculo.Invalido => Unauthorized(new { codigo = "AUTENTICACAO_INVALIDA" }),
        EstadoVinculo.Conflito => Conflict(new { codigo = "IDENTIDADE_EXTERNA_INDISPONIVEL" }),
        _ => throw new InvalidOperationException("Resultado da vinculação desconhecido.")
    };

    private bool TentarProvedor(string nome, out ProvedorExterno provedor)
    {
        provedor = nome.ToLowerInvariant() switch
        {
            "google" => ProvedorExterno.Google,
            "apple" => ProvedorExterno.Apple,
            _ => 0
        };
        return provedor != 0 && identidades.Disponivel(provedor);
    }

    private bool Identificar(out Guid usuario, out Guid sessao)
    {
        var usuarioValido = Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
        return Guid.TryParse(User.FindFirst("sid")?.Value, out sessao) && sessao != Guid.Empty && usuarioValido;
    }

    public sealed record CadastroExterno(Guid DesafioId, [Required, StringLength(16384)] string IdToken,
        [Required] CadastrarUsuarioRequest Cadastro);

    public sealed record LoginExterno(Guid DesafioId, [Required, StringLength(16384)] string IdToken,
        [StringLength(32)] string? SegundoFator);
    public sealed record ConfirmarVinculo(Guid DesafioId, [Required, StringLength(16384)] string IdToken,
        [Required, StringLength(128)] string Senha);
    public sealed record ConfirmarSenha([Required, StringLength(128)] string Senha);
}
