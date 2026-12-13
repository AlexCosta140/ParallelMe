using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Infrastructure.Repositories.Privacidade;
using static ParallelMe.Application.Abstractions.Privacidade.StatusDesidentificacao;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/privacidade/desidentificacoes/{id:guid}/retencao")]
public sealed class RevisoesRetencaoContaController(RevisoesRetencaoConta revisoes) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Consultar(Guid id, CancellationToken ct)
        => Executar(u => revisoes.ConsultarAsync(u, id, ct));

    [HttpGet("historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => revisoes.HistoricoAsync(u, id, pagina, ct));

    [HttpPut("{escopo}")]
    public Task<IActionResult> Atualizar(Guid id, [StringLength(16)] string escopo, RegistrarRevisao dados, CancellationToken ct)
        => Executar(u => revisoes.AtualizarAsync(u, id, escopo,
            new(dados.Versao, dados.Estado, dados.RevisarEm, dados.ReferenciaEvidencia), ct));

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoDesidentificacao<T>>> acao)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Status switch
        {
            Sucesso => Ok(resultado.Dados),
            Proibido => Forbid(),
            NaoEncontrado => NotFound(),
            Invalido => BadRequest(new { codigo = "REVISAO_RETENCAO_INVALIDA" }),
            Conflito => Conflict(new { codigo = "REVISAO_RETENCAO_ESTADO_OU_VERSAO" }),
            _ => throw new InvalidOperationException("Resultado de revisão de retenção inesperado.")
        };
    }

    public sealed record RegistrarRevisao([Required] string Estado, DateOnly? RevisarEm,
        [Required, RegularExpression("^[A-Za-z0-9_-]{6,64}$")] string ReferenciaEvidencia,
        [Range(0, long.MaxValue)] long Versao);
}
