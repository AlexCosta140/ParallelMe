using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[Route("api/vidas/{vidaId:guid}/conversas/compartilhamentos/continuos")]
public sealed class CompartilhamentosContinuosController(GestaoCompartilhamentos gestao)
    : GestaoCompartilhamentosController(gestao, ModoCompartilhamento.Continuo)
{
}

[Route("api/vidas/{vidaId:guid}/conversas/compartilhamentos/copias")]
public sealed class CompartilhamentosCopiasController(GestaoCompartilhamentos gestao)
    : GestaoCompartilhamentosController(gestao, ModoCompartilhamento.Copia)
{
}

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class GestaoCompartilhamentosController(GestaoCompartilhamentos gestao, ModoCompartilhamento modo) : ControllerBase
{
    [HttpGet("enviados")]
    public Task<IActionResult> Enviados(Guid vidaId, [Range(1, 2)] byte? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => gestao.EnviadosAsync(u, vidaId, modo, null, status, pagina, ct));

    [HttpGet("enviados/resumo")]
    public Task<IActionResult> ResumoEnviados(Guid vidaId, CancellationToken ct)
        => ConsultarAsync(u => gestao.ResumoEnviadosAsync(u, vidaId, modo, ct));

    [HttpGet("conversas/{conversaId:guid}/enviados")]
    public Task<IActionResult> EnviadosDaConversa(Guid vidaId, Guid conversaId, [Range(1, 2)] byte? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => gestao.EnviadosAsync(u, vidaId, modo, conversaId, status, pagina, ct));

    [HttpGet("enviados/{id:guid}")]
    public Task<IActionResult> Enviado(Guid vidaId, Guid id, CancellationToken ct)
        => ConsultarAsync(u => gestao.EnviadoAsync(u, vidaId, modo, id, ct));

    [HttpGet("enviados/{id:guid}/destinatarios")]
    public Task<IActionResult> Destinatarios(Guid vidaId, Guid id, bool incluirRemovidos = false,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => gestao.DestinatariosAsync(u, vidaId, modo, id, incluirRemovidos, pagina, ct));

    [HttpGet("enviados/{id:guid}/candidatos")]
    public Task<IActionResult> Candidatos(Guid vidaId, Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => gestao.CandidatosAsync(u, vidaId, modo, id, pagina, ct));

    [HttpGet("enviados/{id:guid}/historico")]
    public Task<IActionResult> Historico(Guid vidaId, Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => gestao.HistoricoAsync(u, vidaId, modo, id, pagina, ct));

    [HttpPut("enviados/{id:guid}/publico")]
    public Task<IActionResult> SubstituirPublico(Guid vidaId, Guid id, PublicoRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, id, dados.VersaoPublico, AlteracaoPublico.Substituir, dados.Destinatarios, dados.Escopo, ct);

    [HttpPut("enviados/{id:guid}/destinatarios/{usuarioId:guid}")]
    public Task<IActionResult> Adicionar(Guid vidaId, Guid id, Guid usuarioId, VersaoPublicoRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, id, dados.VersaoPublico, AlteracaoPublico.Adicionar, [usuarioId], 2, ct);

    [HttpPost("enviados/{id:guid}/destinatarios/{usuarioId:guid}/remocao")]
    public Task<IActionResult> Remover(Guid vidaId, Guid id, Guid usuarioId, VersaoPublicoRequest dados, CancellationToken ct)
        => usuarioId == Guid.Empty
            ? Task.FromResult<IActionResult>(BadRequest(new { codigo = "COMPARTILHAMENTO_DESTINATARIOS_INVALIDOS" }))
            : AlterarAsync(vidaId, id, dados.VersaoPublico, AlteracaoPublico.Remover, [usuarioId], 2, ct);

    [HttpGet("recebidos")]
    public Task<IActionResult> Recebidos(Guid vidaId, bool arquivados = false, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => ConsultarAsync(u => gestao.RecebidosAsync(u, vidaId, modo, arquivados, pagina, ct));

    [HttpGet("recebidos/resumo")]
    public Task<IActionResult> ResumoRecebidos(Guid vidaId, CancellationToken ct)
        => ConsultarAsync(u => gestao.ResumoRecebidosAsync(u, vidaId, modo, ct));

    [HttpGet("recebidos/{id:guid}")]
    public Task<IActionResult> Recebido(Guid vidaId, Guid id, CancellationToken ct)
        => ConsultarAsync(u => gestao.RecebidoAsync(u, vidaId, modo, id, ct));

    [HttpPut("recebidos/{id:guid}/arquivo")]
    public Task<IActionResult> Arquivar(Guid vidaId, Guid id, CancellationToken ct)
        => ArquivarAsync(vidaId, id, true, ct);

    [HttpDelete("recebidos/{id:guid}/arquivo")]
    public Task<IActionResult> Desarquivar(Guid vidaId, Guid id, CancellationToken ct)
        => ArquivarAsync(vidaId, id, false, ct);

    private async Task<IActionResult> AlterarAsync(Guid vida, Guid id, byte[] versao, AlteracaoPublico alteracao,
        Guid[] destinatarios, byte escopo, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var (resultado, dados) = await gestao.AlterarAsync(usuario, vida, modo, id, versao, alteracao, destinatarios, escopo, ct);
        return Responder(resultado, dados);
    }

    private async Task<IActionResult> ArquivarAsync(Guid vida, Guid id, bool arquivar, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return Responder(await gestao.ArquivarAsync(usuario, vida, modo, id, arquivar, ct), null);
    }

    private async Task<IActionResult> ConsultarAsync<T>(Func<Guid, Task<T?>> consultar) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await consultar(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoPublico resultado, object? dados) => resultado switch
    {
        ResultadoPublico.Sucesso => dados is null ? NoContent() : Ok(dados),
        ResultadoPublico.NaoEncontrado => NotFound(),
        ResultadoPublico.Proibido => Forbid(),
        ResultadoPublico.Conflito => Conflict(new { codigo = "COMPARTILHAMENTO_ESTADO_INCOMPATIVEL" }),
        ResultadoPublico.DestinatariosInvalidos => BadRequest(new { codigo = "COMPARTILHAMENTO_DESTINATARIOS_INVALIDOS" }),
        _ => throw new InvalidOperationException("Resultado de compartilhamento desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record VersaoPublicoRequest([Required, MinLength(8), MaxLength(8)] byte[] VersaoPublico);

    public sealed record PublicoRequest([Required, MinLength(8), MaxLength(8)] byte[] VersaoPublico,
        [Range(1, 2)] byte Escopo, [Required, MaxLength(50)] Guid[] Destinatarios);
}
