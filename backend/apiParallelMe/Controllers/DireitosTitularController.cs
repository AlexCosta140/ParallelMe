using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.DTOs.Privacidade;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/privacidade")]
public sealed class DireitosTitularController(IDireitosTitular direitos) : ControllerBase
{
    [HttpGet("solicitacoes")]
    public async Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Ok(await direitos.ListarAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpGet("solicitacoes/{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var solicitacao = await direitos.ObterAsync(usuario, id, ct);
        return solicitacao is null ? NotFound() : Ok(solicitacao);
    }

    [HttpPost("solicitacoes")]
    public async Task<IActionResult> Abrir(SolicitarDireitoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var id = await direitos.AbrirAsync(usuario, dados, ct);
        return CreatedAtAction(nameof(Obter), new { id }, new { solicitacaoPrivacidadeId = id });
    }

    [HttpPost("solicitacoes/{id:guid}/cancelar")]
    public async Task<IActionResult> Cancelar(Guid id, CancellationToken ct)
        => Identificar(out var usuario) ? Resultado(await direitos.CancelarAsync(usuario, id, ct)) : Unauthorized();

    [HttpGet("consentimentos")]
    public async Task<IActionResult> Consentimentos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Ok(await direitos.ConsentimentosAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpPost("consentimentos/{id:guid}/revogar")]
    public async Task<IActionResult> Revogar(Guid id, CancellationToken ct)
        => Identificar(out var usuario) ? Resultado(await direitos.RevogarAsync(usuario, id, ct)) : Unauthorized();

    private IActionResult Resultado(ResultadoDireito resultado) => resultado switch
    {
        ResultadoDireito.Sucesso => NoContent(),
        ResultadoDireito.NaoEncontrado => NotFound(),
        ResultadoDireito.Conflito => Conflict(),
        _ => throw new InvalidOperationException("Resultado de privacidade desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
