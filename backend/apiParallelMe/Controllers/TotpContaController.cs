using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Infrastructure.Repositories.Seguranca;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/autenticacao/dois-fatores")]
public sealed class TotpContaController(TotpConta totp) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Estado(CancellationToken ct)
        => Identificar(out var usuario, out _) ? Ok(await totp.EstadoAsync(usuario, ct)) : Unauthorized();

    [HttpGet("cadastro")]
    public async Task<IActionResult> Pendente(CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();
        var pendente = await totp.PendenteAsync(usuario, sessao, ct);
        return pendente is null ? NotFound() : Ok(pendente);
    }

    [HttpPost("cadastro")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public Task<IActionResult> Iniciar(SenhaAtual dados, CancellationToken ct)
        => Alterar(dados.Senha, MudancaTotp.Iniciar, null, null, ct);

    [HttpPost("cadastro/{id:guid}/confirmacao")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public Task<IActionResult> Confirmar(Guid id, Prova dados, CancellationToken ct)
        => Alterar(dados.Senha, MudancaTotp.Confirmar, id, dados.Codigo, ct);

    [HttpPost("cadastro/{id:guid}/cancelamento")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public Task<IActionResult> Cancelar(Guid id, SenhaAtual dados, CancellationToken ct)
        => Alterar(dados.Senha, MudancaTotp.Cancelar, id, null, ct);

    [HttpPost("desativacao")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public Task<IActionResult> Desativar(Prova dados, CancellationToken ct)
        => Alterar(dados.Senha, MudancaTotp.Desativar, null, dados.Codigo, ct);

    [HttpGet("codigos-recuperacao")]
    public async Task<IActionResult> Codigos(CancellationToken ct)
        => Identificar(out var usuario, out _) ? Ok(new { disponiveis = await totp.ContarCodigosAsync(usuario, ct) }) : Unauthorized();

    [HttpPost("codigos-recuperacao")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public Task<IActionResult> Regenerar(Prova dados, CancellationToken ct)
        => Alterar(dados.Senha, MudancaTotp.Regenerar, null, dados.Codigo, ct);

    [HttpGet("historico")]
    public async Task<IActionResult> Historico([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario, out _) ? Ok(await totp.EventosAsync(usuario, pagina, ct)) : Unauthorized();

    private async Task<IActionResult> Alterar(string senha, MudancaTotp mudanca, Guid? id, string? codigo, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();
        var resultado = await totp.AlterarAsync(usuario, sessao, senha, mudanca, id, codigo, ct);
        return resultado.Status switch
        {
            StatusTotp.Sucesso => resultado.Dados is null ? NoContent() : Ok(resultado.Dados),
            StatusTotp.CredenciaisInvalidas => Unauthorized(new { codigo = "AUTENTICACAO_INVALIDA" }),
            StatusTotp.Conflito => Conflict(new { codigo = "CADASTRO_TOTP_INDISPONIVEL" }),
            _ => throw new InvalidOperationException("Resultado TOTP desconhecido.")
        };
    }

    private bool Identificar(out Guid usuario, out Guid sessao)
    {
        var usuarioValido = Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
        return Guid.TryParse(User.FindFirst("sid")?.Value, out sessao) && sessao != Guid.Empty && usuarioValido;
    }

    public sealed record SenhaAtual([Required, StringLength(128)] string Senha);
    public sealed record Prova([Required, StringLength(128)] string Senha,
        [Required, RegularExpression("^(?:[0-9]{6}|[0-9a-fA-F]{32})$")] string Codigo);
}
