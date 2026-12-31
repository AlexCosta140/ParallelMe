using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Usuarios;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/usuarios")]
public sealed class FotoPerfilController(IFotoPerfil fotos) : ControllerBase
{
    [HttpGet("{usuarioId:guid}/foto")]
    public async Task<IActionResult> Obter(Guid usuarioId, CancellationToken ct)
    {
        if (!Identificar(out var leitor))
            return Unauthorized();

        var foto = await fotos.ObterAsync(leitor, usuarioId, ct);
        if (foto is null)
            return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        return File(foto.Conteudo, foto.TipoMime);
    }

    [HttpPut("me/foto")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(IFotoPerfil.LimiteBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = IFotoPerfil.LimiteBytes)]
    public async Task<IActionResult> Salvar(IFormFile arquivo, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (arquivo.Length is 0 or > IFotoPerfil.LimiteBytes)
            return Responder(StatusFotoPerfil.Invalida);
        using var buffer = new MemoryStream((int)arquivo.Length);
        await arquivo.CopyToAsync(buffer, ct);
        return Responder(await fotos.SalvarAsync(usuario, buffer.ToArray(), ct));
    }

    [HttpDelete("me/foto")]
    public async Task<IActionResult> Remover(CancellationToken ct)
        => Identificar(out var usuario) ? Responder(await fotos.RemoverAsync(usuario, ct)) : Unauthorized();

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    private IActionResult Responder(StatusFotoPerfil status) => status switch
    {
        StatusFotoPerfil.Sucesso => NoContent(),
        StatusFotoPerfil.NaoEncontrado => NotFound(),
        StatusFotoPerfil.Invalida => BadRequest(new { codigo = "FOTO_PERFIL_INVALIDA" }),
        _ => throw new InvalidOperationException("Resultado de foto desconhecido.")
    };
}
