using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/capa")]
public sealed class CapaVidaController(ICapaVida capa) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(Guid vidaId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var imagem = await capa.ObterCapaVidaAsync(usuario, vidaId, ct);
        if (imagem is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(imagem.Conteudo, imagem.TipoMime);
    }

    [HttpPut]
    public Task<IActionResult> Definir(Guid vidaId, DefinirCapaRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, new(dados.HistoriaId, dados.ArquivoId), dados.VersaoRegistro, ct);

    [HttpDelete]
    public Task<IActionResult> Remover(Guid vidaId, [FromHeader(Name = "If-Match"), Required] string versao, CancellationToken ct)
    {
        var registro = new byte[8];
        if (versao.Length < 2 || versao[0] != '"' || versao[^1] != '"' ||
            !Convert.TryFromBase64Chars(versao.AsSpan(1, versao.Length - 2), registro, out var tamanho) || tamanho != registro.Length)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "VIDA_VERSAO_INVALIDA" }));
        return AlterarAsync(vidaId, null, registro, ct);
    }

    private async Task<IActionResult> AlterarAsync(Guid vida, OrigemCapaVida? origem, byte[] versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return (await capa.AlterarCapaVidaAsync(usuario, vida, origem, versao, ct)) switch
        {
            ResultadoCapaVida.Sucesso => NoContent(),
            ResultadoCapaVida.NaoEncontrada => NotFound(),
            ResultadoCapaVida.Proibida => Forbid(),
            ResultadoCapaVida.VersaoDesatualizada => Conflict(new { codigo = "VIDA_VERSAO_DESATUALIZADA" }),
            ResultadoCapaVida.ImagemInvalida => BadRequest(new { codigo = "VIDA_CAPA_IMAGEM_INVALIDA" }),
            _ => throw new InvalidOperationException("Resultado de capa desconhecido.")
        };
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record DefinirCapaRequest(Guid HistoriaId, Guid ArquivoId,
        [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
}
