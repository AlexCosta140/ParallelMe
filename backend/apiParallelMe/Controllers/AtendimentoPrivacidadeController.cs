using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Privacidade;
using static ParallelMe.Application.Abstractions.Privacidade.StatusAtendimentoPrivacidade;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/privacidade/solicitacoes")]
public sealed class AtendimentoPrivacidadeController(IAtendimentoPrivacidade atendimento) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Listar(
        [RegularExpression("RECEBIDA|EM_ANALISE|AGUARDANDO_TITULAR|DEFERIDA|PARCIALMENTE_DEFERIDA|INDEFERIDA|CONCLUIDA|CANCELADA")] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => atendimento.ListarAsync(u, status, pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) => Consultar(u => atendimento.ObterAsync(u, id, ct));

    [HttpGet("{id:guid}/historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => atendimento.HistoricoAsync(u, id, pagina, ct));

    [HttpPut("{id:guid}/responsavel")]
    public Task<IActionResult> Assumir(Guid id, AssumirSolicitacao dados, CancellationToken ct)
        => Alterar(u => atendimento.AssumirAsync(u, id, dados, ct));

    [HttpPost("{id:guid}/complemento")]
    public Task<IActionResult> PedirComplemento(Guid id, PedirComplemento dados, CancellationToken ct)
        => Alterar(u => atendimento.SolicitarComplementoAsync(u, id, dados, ct));

    [HttpPut("{id:guid}/decisao")]
    public Task<IActionResult> Decidir(Guid id, DecidirSolicitacao dados, CancellationToken ct)
        => Alterar(u => atendimento.DecidirAsync(u, id, dados, ct));

    [HttpPost("~/api/privacidade/solicitacoes/{id:guid}/complemento")]
    public Task<IActionResult> ResponderComplemento(Guid id, ResponderComplemento dados, CancellationToken ct)
        => Alterar(u => atendimento.ComplementarAsync(u, id, dados, ct));

    private async Task<IActionResult> Alterar(Func<Guid, Task<StatusAtendimentoPrivacidade>> acao)
        => Identificar(out var usuario) ? Responder(await acao(usuario)) : Unauthorized();

    private async Task<IActionResult> Consultar<T>(Func<Guid, Task<ResultadoAtendimentoPrivacidade<T>>> acao)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Status == Sucesso ? Ok(resultado.Dados) : Responder(resultado.Status);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    private IActionResult Responder(StatusAtendimentoPrivacidade status) => status switch
    {
        Sucesso => NoContent(),
        Proibido => Forbid(),
        NaoEncontrado => NotFound(),
        Invalido => BadRequest(new { codigo = "PRIVACIDADE_ATENDIMENTO_INVALIDO" }),
        Conflito => Conflict(new { codigo = "PRIVACIDADE_ATENDIMENTO_CONFLITO" }),
        _ => throw new InvalidOperationException("Resultado de privacidade desconhecido.")
    };
}
