using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Privacidade;
using static ParallelMe.Application.Abstractions.Privacidade.StatusPolitica;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/privacidade/politicas")]
public sealed class GestaoPoliticasController(IGestaoPoliticas politicas, IAceitesPoliticas aceites) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Listar([StringLength(80)] string? codigo, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) => Executar(u => politicas.ListarAsync(u, codigo?.Trim(), pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) => Executar(u => politicas.ObterAsync(u, id, ct));

    [HttpGet("{id:guid}/historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => politicas.HistoricoAsync(u, id, pagina, ct));

    [HttpPost]
    public Task<IActionResult> Criar(CriarPolitica dados, CancellationToken ct)
        => Executar(u => politicas.CriarAsync(u, dados, ct),
            p => CreatedAtAction(nameof(Obter), new { id = p.PoliticaPrivacidadeId }, p));

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Editar(Guid id, EditarPolitica dados, CancellationToken ct)
        => Executar(u => politicas.EditarAsync(u, id, dados, ct));

    [HttpPut("{id:guid}/publicacao")]
    public Task<IActionResult> Publicar(Guid id, AlterarPublicacao dados, CancellationToken ct)
        => Executar(u => politicas.PublicarAsync(u, id, dados.VersaoGestao, ct));

    [HttpPost("{id:guid}/retirada")]
    public Task<IActionResult> Retirar(Guid id, AlterarPublicacao dados, CancellationToken ct)
        => Executar(u => politicas.RetirarAsync(u, id, dados.VersaoGestao, ct));

    [HttpGet("~/api/privacidade/politicas/pendentes")]
    public async Task<IActionResult> Pendentes([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Ok(await aceites.PendentesAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpGet("~/api/privacidade/politicas/aceites")]
    public async Task<IActionResult> MeusAceites([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Ok(await aceites.HistoricoAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpPut("~/api/privacidade/politicas/{id:guid}/aceite")]
    public async Task<IActionResult> Aceitar(Guid id, AceitarPolitica dados, CancellationToken ct)
        => Identificar(out var usuario) ? Responder(await aceites.AceitarAsync(usuario, id, dados, ct)) : Unauthorized();

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoPolitica<T>>> acao,
        Func<T, IActionResult>? sucesso = null)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Status == Sucesso
            ? sucesso is null ? Ok(resultado.Dados) : sucesso(resultado.Dados!)
            : Responder(resultado.Status);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    private IActionResult Responder(StatusPolitica status) => status switch
    {
        Sucesso => NoContent(),
        Proibido => Forbid(),
        NaoEncontrado => NotFound(),
        Invalido => BadRequest(new { codigo = "POLITICA_DADOS_INVALIDOS" }),
        Conflito => Conflict(new { codigo = "POLITICA_CONFLITO" }),
        _ => throw new InvalidOperationException("Resultado de política desconhecido.")
    };
}
