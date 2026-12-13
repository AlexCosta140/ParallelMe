using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[Route("api/vidas/{vidaId:guid}/historias/{conteudoId:guid}/comentarios")]
public sealed class ComentariosHistoriasController(ComentariosConteudo comentarios)
    : ComentariosConteudoController(comentarios, TipoConteudoComentado.Historia)
{
}

[Route("api/vidas/{vidaId:guid}/memorias/{conteudoId:guid}/comentarios")]
public sealed class ComentariosMemoriasController(ComentariosConteudo comentarios)
    : ComentariosConteudoController(comentarios, TipoConteudoComentado.Memoria)
{
}

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class ComentariosConteudoController(ComentariosConteudo comentarios, TipoConteudoComentado tipo) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Listar(Guid vidaId, Guid conteudoId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ListarAsync(vidaId, conteudoId, ListaComentarios.Principais, null, pagina, ct);

    [HttpGet("meus")]
    public Task<IActionResult> Meus(Guid vidaId, Guid conteudoId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ListarAsync(vidaId, conteudoId, ListaComentarios.Meus, null, pagina, ct);

    [HttpGet("ocultos")]
    public Task<IActionResult> Ocultos(Guid vidaId, Guid conteudoId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ListarAsync(vidaId, conteudoId, ListaComentarios.Ocultos, null, pagina, ct);

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo(Guid vidaId, Guid conteudoId, CancellationToken ct)
        => ExecutarAsync(vidaId, conteudoId, (u, a) => comentarios.ResumoAsync(u, a, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid vidaId, Guid conteudoId, Guid id, CancellationToken ct)
        => ExecutarAsync(vidaId, conteudoId, (u, a) => comentarios.ObterAsync(u, a, id, ct));

    [HttpGet("{id:guid}/respostas")]
    public Task<IActionResult> Respostas(Guid vidaId, Guid conteudoId, Guid id,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ListarAsync(vidaId, conteudoId, ListaComentarios.Respostas, id, pagina, ct);

    [HttpGet("{id:guid}/moderacao/historico")]
    public Task<IActionResult> Historico(Guid vidaId, Guid conteudoId, Guid id,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ExecutarAsync(vidaId, conteudoId, (u, a) => comentarios.HistoricoAsync(u, a, id, pagina, ct));

    [HttpPost]
    public Task<IActionResult> Criar(Guid vidaId, Guid conteudoId, CriarComentarioRequest dados, CancellationToken ct)
        => CriarAsync(vidaId, conteudoId, null, dados, ct);

    [HttpPost("{id:guid}/respostas")]
    public Task<IActionResult> Responder(Guid vidaId, Guid conteudoId, Guid id, CriarComentarioRequest dados, CancellationToken ct)
        => CriarAsync(vidaId, conteudoId, id, dados, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Editar(Guid vidaId, Guid conteudoId, Guid id, EditarComentarioRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, conteudoId, id, AlteracaoComentario.Editar, dados.VersaoRegistro, dados.Texto.Trim(), ct);

    [HttpPost("{id:guid}/exclusao")]
    public Task<IActionResult> Excluir(Guid vidaId, Guid conteudoId, Guid id, VersaoComentarioRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, conteudoId, id, AlteracaoComentario.Excluir, dados.VersaoRegistro, null, ct);

    [HttpPut("{id:guid}/fixacao")]
    public Task<IActionResult> Fixar(Guid vidaId, Guid conteudoId, Guid id, VersaoComentarioRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, conteudoId, id, AlteracaoComentario.Fixar, dados.VersaoRegistro, null, ct);

    [HttpPost("{id:guid}/desfixacao")]
    public Task<IActionResult> Desfixar(Guid vidaId, Guid conteudoId, Guid id, VersaoComentarioRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, conteudoId, id, AlteracaoComentario.Desfixar, dados.VersaoRegistro, null, ct);

    [HttpPost("{id:guid}/ocultacao")]
    public Task<IActionResult> Ocultar(Guid vidaId, Guid conteudoId, Guid id, OcultarComentarioRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, conteudoId, id, AlteracaoComentario.Ocultar, dados.VersaoRegistro, dados.Motivo.Trim(), ct);

    [HttpPost("{id:guid}/restauracao")]
    public Task<IActionResult> Restaurar(Guid vidaId, Guid conteudoId, Guid id, VersaoComentarioRequest dados, CancellationToken ct)
        => AlterarAsync(vidaId, conteudoId, id, AlteracaoComentario.Restaurar, dados.VersaoRegistro, null, ct);

    private Task<IActionResult> ListarAsync(Guid vida, Guid conteudo, ListaComentarios lista, Guid? pai, int pagina, CancellationToken ct)
        => ExecutarAsync(vida, conteudo, (u, a) => comentarios.ListarAsync(u, a, lista, pai, pagina, ct));

    private async Task<IActionResult> CriarAsync(Guid vida, Guid conteudo, Guid? pai, CriarComentarioRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "COMENTARIO_CHAVE_OBRIGATORIA" });
        var (resultado, comentario) = await comentarios.CriarAsync(usuario, new(vida, tipo, conteudo),
            pai, dados.Idempotencia, dados.Texto.Trim(), ct);
        return resultado == ResultadoComentario.Sucesso
            ? CreatedAtAction(nameof(Obter), new { vidaId = vida, conteudoId = conteudo, id = comentario!.ComentarioId }, comentario)
            : Resultado(resultado, comentario);
    }

    private Task<IActionResult> AlterarAsync(Guid vida, Guid conteudo, Guid id, AlteracaoComentario alteracao,
        byte[] versao, string? valor, CancellationToken ct)
        => versao.Length != 8 ? Task.FromResult<IActionResult>(BadRequest(new { codigo = "COMENTARIO_VERSAO_INVALIDA" }))
            : ExecutarAsync(vida, conteudo, (u, a) => comentarios.AlterarAsync(u, a, id, alteracao, versao, valor, ct));

    private async Task<IActionResult> ExecutarAsync<T>(Guid vida, Guid conteudo,
        Func<Guid, AlvoComentario, Task<(ResultadoComentario, T?)>> executar) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var (resultado, dados) = await executar(usuario, new(vida, tipo, conteudo));
        return Resultado(resultado, dados);
    }

    private IActionResult Resultado(ResultadoComentario resultado, object? dados) => resultado switch
    {
        ResultadoComentario.Sucesso => dados is null ? NoContent() : Ok(dados),
        ResultadoComentario.Proibido => Forbid(),
        ResultadoComentario.NaoEncontrado => NotFound(),
        ResultadoComentario.Conflito => Conflict(new { codigo = "COMENTARIO_ESTADO_INCOMPATIVEL" }),
        _ => throw new InvalidOperationException("Resultado de comentário desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CriarComentarioRequest(Guid Idempotencia, [Required, StringLength(2000)] string Texto);
    public sealed record EditarComentarioRequest([Required] byte[] VersaoRegistro, [Required, StringLength(2000)] string Texto);
    public sealed record VersaoComentarioRequest([Required] byte[] VersaoRegistro);
    public sealed record OcultarComentarioRequest([Required] byte[] VersaoRegistro, [Required, StringLength(500)] string Motivo);
}
