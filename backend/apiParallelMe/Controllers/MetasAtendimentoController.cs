using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte")]
public sealed class MetasAtendimentoController(MetasAtendimento metas) : ControllerBase
{
    [HttpGet("metas-atendimento")]
    public Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(() => metas.ListarAsync(pagina, ct), ct);

    [HttpGet("metas-atendimento/{categoria:int:min(1):max(32767)}")]
    public Task<IActionResult> Obter(short categoria, CancellationToken ct)
        => ConsultarAsync(() => metas.ObterAsync(categoria, ct), ct);

    [HttpGet("metas-atendimento/{categoria:int:min(1):max(32767)}/historico")]
    public Task<IActionResult> Historico(short categoria, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(() => metas.HistoricoAsync(categoria, pagina, ct), ct);

    [HttpPut("metas-atendimento/{categoria:int:min(1):max(32767)}")]
    public Task<IActionResult> Definir(short categoria, AlterarMetaRequest dados, CancellationToken ct)
    {
        if (dados.MinutosResolucao < dados.MinutosResposta)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "SUPORTE_METAS_INVALIDAS" }));
        return AlterarAsync(categoria, dados.Versao!.Value, dados.MinutosResposta, dados.MinutosResolucao, ct);
    }

    [HttpDelete("metas-atendimento/{categoria:int:min(1):max(32767)}")]
    public Task<IActionResult> Desativar(short categoria, [FromQuery, Required, Range(typeof(long), "0", "9223372036854775807")] long? versao, CancellationToken ct)
        => AlterarAsync(categoria, versao!.Value, null, null, ct);

    [HttpGet("prazos/vencidos")]
    public Task<IActionResult> Vencidos([Range(1, short.MaxValue)] short? categoria,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(() => metas.FilaAsync(categoria, pagina, ct), ct);

    [HttpGet("prazos/resumo")]
    public Task<IActionResult> Resumo([Range(1, short.MaxValue)] short? categoria,
        [Range(1, 365)] int dias = 30, CancellationToken ct = default)
        => ConsultarAsync(() => metas.ResumoAsync(categoria, dias, ct), ct);

    [HttpGet("chamados/{id:guid}/prazo")]
    public Task<IActionResult> PrazoChamado(Guid id, CancellationToken ct)
        => ConsultarAsync(() => metas.PrazoAsync(id, null, ct), ct);

    [HttpGet("/api/suporte/chamados/{id:guid}/prazo")]
    public async Task<IActionResult> PrazoTitular(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var prazo = await metas.PrazoAsync(id, usuario, ct);
        return prazo is null ? NotFound() : Ok(prazo);
    }

    private async Task<IActionResult> AlterarAsync(short categoria, long versao, int? resposta, int? resolucao, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (resultado, meta) = await metas.AlterarAsync(operador, categoria, versao, resposta, resolucao, ct);
        return resultado switch
        {
            ResultadoTriagem.Sucesso => Ok(meta),
            ResultadoTriagem.NaoEncontrado => NotFound(),
            ResultadoTriagem.Proibido => Forbid(),
            ResultadoTriagem.Conflito => Conflict(new { codigo = "SUPORTE_META_VERSAO_DESATUALIZADA" }),
            _ => throw new InvalidOperationException("Resultado de meta de atendimento desconhecido.")
        };
    }

    private async Task<IActionResult> ConsultarAsync<T>(Func<Task<T>> consultar, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await metas.PodeConsultarAsync(operador, ct))
            return Forbid();
        var dados = await consultar();
        return dados is null ? NotFound() : Ok(dados);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record AlterarMetaRequest([Required, Range(typeof(long), "0", "9223372036854775807")] long? Versao,
        [Range(1, 43200)] int MinutosResposta, [Range(1, 43200)] int MinutosResolucao);
}
