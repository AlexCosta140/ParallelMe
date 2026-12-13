using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/suporte")]
public sealed class SuporteController(ISuporteUsuario suporte) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("categorias")]
    public async Task<IActionResult> Categorias(CancellationToken ct) => Ok(await suporte.CategoriasAsync(ct));

    [AllowAnonymous]
    [HttpGet("artigos")]
    public async Task<IActionResult> Artigos(short? categoria, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) => Ok(await suporte.ArtigosAsync(categoria, pagina, ct));

    [AllowAnonymous]
    [HttpGet("artigos/{slug}")]
    public async Task<IActionResult> ObterArtigo([StringLength(180)] string slug, CancellationToken ct)
    {
        var artigo = await suporte.ObterArtigoAsync(slug, ct);
        return artigo is null ? NotFound() : Ok(artigo);
    }

    [HttpGet("chamados")]
    public async Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        return Ok(await suporte.ListarAsync(usuario, pagina, ct));
    }

    [HttpGet("chamados/{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var chamado = await suporte.ObterAsync(usuario, id, ct);
        return chamado is null ? NotFound() : Ok(chamado);
    }

    [HttpPost("chamados")]
    public async Task<IActionResult> Abrir(AbrirChamadoRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var id = await suporte.AbrirAsync(usuario, dados, ct);
        return id is null
            ? BadRequest(new { codigo = "SUPORTE_CATEGORIA_OU_STATUS_INDISPONIVEL" })
            : CreatedAtAction(nameof(Obter), new { id }, new { chamadoId = id });
    }

    [HttpGet("chamados/{id:guid}/mensagens")]
    public async Task<IActionResult> Mensagens(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var mensagens = await suporte.MensagensAsync(usuario, id, pagina, ct);
        return mensagens is null ? NotFound() : Ok(mensagens);
    }

    [HttpGet("chamados/{id:guid}/historico")]
    public async Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var eventos = await suporte.HistoricoAsync(usuario, id, pagina, ct);
        return eventos is null ? NotFound() : Ok(eventos);
    }

    [HttpPost("chamados/{id:guid}/mensagens")]
    public async Task<IActionResult> Responder(Guid id, ResponderChamadoRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        return (await suporte.ResponderAsync(usuario, id, dados.Mensagem, ct)) switch
        {
            ResultadoMensagemChamado.Sucesso => NoContent(),
            ResultadoMensagemChamado.NaoEncontrado => NotFound(),
            ResultadoMensagemChamado.Finalizado => Conflict(new { codigo = "SUPORTE_CHAMADO_FINALIZADO" }),
            _ => throw new InvalidOperationException("Resultado de suporte desconhecido.")
        };
    }

    private bool IdentificarUsuario(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
