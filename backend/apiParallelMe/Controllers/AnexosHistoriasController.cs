using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/historias/{historiaId:guid}/anexos")]
public sealed class AnexosHistoriasController(IHistoriaRepository historias) : ControllerBase
{
    private const int LimiteArquivo = FormatosMidiaHistoria.LimiteBytes;

    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, Guid historiaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var anexos = await historias.ListarAnexosAsync(usuario, vidaId, historiaId, pagina, ct);
        return anexos is null ? NotFound() : Ok(anexos);
    }

    [HttpGet("{arquivoId:guid}")]
    public async Task<IActionResult> Baixar(Guid vidaId, Guid historiaId, Guid arquivoId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var anexo = await historias.BaixarAnexoAsync(usuario, vidaId, historiaId, arquivoId, ct);
        if (anexo is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(anexo.Conteudo, "application/octet-stream", anexo.NomeOriginal);
    }

    [HttpPut("{arquivoId:guid}")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimiteArquivo + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteArquivo)]
    public async Task<IActionResult> Enviar(Guid vidaId, Guid historiaId, Guid arquivoId,
        IFormFile arquivo, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (arquivoId == Guid.Empty || arquivo.Length is 0 or > LimiteArquivo)
            return BadRequest(new { codigo = "HISTORIA_ANEXO_INVALIDO" });

        using var buffer = new MemoryStream((int)arquivo.Length);
        await arquivo.CopyToAsync(buffer, ct);
        var resultado = await historias.EnviarAnexoAsync(usuario, vidaId, historiaId, arquivoId,
            arquivo.FileName, buffer.ToArray(), ct);
        return resultado switch
        {
            ResultadoAnexoHistoria.Sucesso => NoContent(),
            ResultadoAnexoHistoria.NaoEncontrado => NotFound(),
            ResultadoAnexoHistoria.Proibido => Forbid(),
            ResultadoAnexoHistoria.ArquivoInvalido => BadRequest(new { codigo = "HISTORIA_ANEXO_INVALIDO" }),
            ResultadoAnexoHistoria.CotaInsuficiente => Conflict(new { codigo = "ARMAZENAMENTO_COTA_INSUFICIENTE" }),
            ResultadoAnexoHistoria.Conflito => Conflict(new { codigo = "HISTORIA_ANEXO_OPERACAO_EM_CONFLITO" }),
            _ => throw new InvalidOperationException("Resultado de anexo desconhecido.")
        };
    }

    [HttpGet("lixeira")]
    public async Task<IActionResult> Lixeira(Guid vidaId, Guid historiaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var anexos = await historias.ListarAnexosLixeiraAsync(usuario, vidaId, historiaId, pagina, ct);
        return anexos is null ? NotFound() : Ok(anexos);
    }

    [HttpDelete("{arquivoId:guid}")]
    public async Task<IActionResult> Excluir(Guid vidaId, Guid historiaId, Guid arquivoId,
        [FromServices] IParametroSistemaService parametros, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        const string chave = "ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS";
        var dias = (await parametros.ObterObrigatoriosAsync([chave], ct)).ObterInteiro(chave);
        if (dias <= 0 || dias > (DateTime.MaxValue - DateTime.UtcNow).TotalDays)
            throw new ParametroSistemaIndisponivelException("Prazo de recuperação de anexos inválido.");

        return ResponderLixeira(await historias.AlterarLixeiraAnexoAsync(usuario, vidaId, historiaId, arquivoId, dias, ct));
    }

    [HttpPut("lixeira/{arquivoId:guid}")]
    public async Task<IActionResult> Restaurar(Guid vidaId, Guid historiaId, Guid arquivoId, CancellationToken ct)
        => Identificar(out var usuario)
            ? ResponderLixeira(await historias.AlterarLixeiraAnexoAsync(usuario, vidaId, historiaId, arquivoId, null, ct))
            : Unauthorized();

    private IActionResult ResponderLixeira(ResultadoAnexoHistoria resultado) => resultado switch
    {
        ResultadoAnexoHistoria.Sucesso => NoContent(),
        ResultadoAnexoHistoria.NaoEncontrado => NotFound(),
        ResultadoAnexoHistoria.Proibido => Forbid(),
        ResultadoAnexoHistoria.PrazoExpirado => Conflict(new { codigo = "HISTORIA_ANEXO_PRAZO_EXPIRADO" }),
        ResultadoAnexoHistoria.Conflito => Conflict(new { codigo = "HISTORIA_ANEXO_OPERACAO_EM_CONFLITO" }),
        _ => throw new InvalidOperationException("Resultado de lixeira desconhecido.")
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
