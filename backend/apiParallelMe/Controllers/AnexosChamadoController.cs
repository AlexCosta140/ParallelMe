using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Suporte;
using static ParallelMe.Application.Abstractions.Suporte.AcessoAnexoChamado;
using static ParallelMe.Application.Abstractions.Suporte.StatusAnexoChamado;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/suporte/chamados/{chamadoId:guid}/anexos")]
public sealed class AnexosChamadoController(IAnexosChamado anexos) : ControllerBase
{
    private const string RotaAtendimento = "~/api/admin/suporte/chamados/{chamadoId:guid}/anexos";
    private const string RotaAnexo = "{anexoId:guid}";

    [HttpGet]
    public Task<IActionResult> Listar(Guid chamadoId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default, [FromQuery] Guid? mensagemId = null)
        => ListarAsync(chamadoId, Solicitante, pagina, ct, mensagemId);

    [HttpGet(RotaAtendimento)]
    public Task<IActionResult> ListarAtendimento(Guid chamadoId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ListarAsync(chamadoId, Atendente, pagina, ct);

    [HttpGet(RotaAnexo)]
    public Task<IActionResult> Baixar(Guid chamadoId, Guid anexoId, CancellationToken ct)
        => BaixarAsync(chamadoId, anexoId, Solicitante, ct);

    [HttpGet(RotaAtendimento + "/" + RotaAnexo)]
    public Task<IActionResult> BaixarAtendimento(Guid chamadoId, Guid anexoId, CancellationToken ct)
        => BaixarAsync(chamadoId, anexoId, Atendente, ct);

    [HttpPut(RotaAnexo)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(IAnexosChamado.LimiteArquivo + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = IAnexosChamado.LimiteArquivo)]
    public Task<IActionResult> Enviar(Guid chamadoId, Guid anexoId, IFormFile arquivo,
        [FromForm] Guid? mensagemId, CancellationToken ct)
        => EnviarAsync(chamadoId, anexoId, arquivo, mensagemId, Solicitante, ct);

    [HttpPut(RotaAtendimento + "/" + RotaAnexo)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(IAnexosChamado.LimiteArquivo + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = IAnexosChamado.LimiteArquivo)]
    public Task<IActionResult> EnviarAtendimento(Guid chamadoId, Guid anexoId, IFormFile arquivo,
        [FromForm] Guid? mensagemId, CancellationToken ct)
        => EnviarAsync(chamadoId, anexoId, arquivo, mensagemId, Atendente, ct);

    private async Task<IActionResult> ListarAsync(Guid chamado, AcessoAnexoChamado acesso, int pagina,
        CancellationToken ct, Guid? mensagemId = null)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await anexos.ListarAsync(usuario, chamado, acesso, pagina, ct, mensagemId);
        return resultado.Status == Sucesso ? Ok(resultado.Dados) : Responder(resultado.Status);
    }

    private async Task<IActionResult> BaixarAsync(Guid chamado, Guid anexo, AcessoAnexoChamado acesso, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await anexos.BaixarAsync(usuario, chamado, anexo, acesso, ct);
        if (resultado.Dados is not { } arquivo)
            return Responder(resultado.Status);

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(arquivo.Conteudo, "application/octet-stream", arquivo.NomeArquivo);
    }

    private async Task<IActionResult> EnviarAsync(Guid chamado, Guid anexo, IFormFile arquivo,
        Guid? mensagem, AcessoAnexoChamado acesso, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (arquivo.Length is 0 or > IAnexosChamado.LimiteArquivo)
            return Responder(Invalido);
        using var buffer = new MemoryStream((int)arquivo.Length);
        await arquivo.CopyToAsync(buffer, ct);
        return Responder(await anexos.EnviarAsync(usuario, chamado, anexo, mensagem, acesso,
            arquivo.FileName, buffer.ToArray(), ct));
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    private IActionResult Responder(StatusAnexoChamado status) => status switch
    {
        Sucesso => NoContent(),
        Proibido => Forbid(),
        NaoEncontrado => NotFound(),
        Invalido => BadRequest(new { codigo = "SUPORTE_ANEXO_INVALIDO" }),
        Conflito => Conflict(new { codigo = "SUPORTE_ANEXO_CONFLITO" }),
        Finalizado => Conflict(new { codigo = "SUPORTE_CHAMADO_FINALIZADO" }),
        Limite => Conflict(new { codigo = "SUPORTE_LIMITE_ANEXOS" }),
        _ => throw new InvalidOperationException("Resultado de anexo desconhecido.")
    };
}
