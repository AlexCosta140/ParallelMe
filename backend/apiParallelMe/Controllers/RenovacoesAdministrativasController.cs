using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/comercial/renovacoes")]
public sealed class RenovacoesAdministrativasController(RenovacoesAssinatura renovacoes) : ControllerBase
{
    [HttpGet("politica")]
    public Task<IActionResult> Politica(CancellationToken ct)
        => Executar(u => renovacoes.PoliticaAsync(u, ct));

    [HttpPut("politica")]
    public Task<IActionResult> Atualizar(AlteracaoPolitica dados, CancellationToken ct)
    {
        if (dados.VersaoRegistro.Length != 8 || dados.Motivo.Trim().Length < 10)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "POLITICA_RENOVACAO_INVALIDA" }));
        return Executar(u => renovacoes.AtualizarPoliticaAsync(u, dados.ToleranciaDias!.Value, dados.VersaoRegistro,
            dados.Motivo.Trim(), ct));
    }

    [HttpGet("casos")]
    public Task<IActionResult> Casos([RegularExpression("EM_ATRASO|SUSPENSA")] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => renovacoes.CasosAsync(u, status, pagina, ct));

    [HttpGet("casos/{id:guid}")]
    public Task<IActionResult> Caso(Guid id, CancellationToken ct)
        => Executar(u => renovacoes.CasoAsync(u, id, ct));

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => Executar(u => renovacoes.TotaisAsync(u, ct));

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoRenovacao<T>>> acao)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Resultado switch
        {
            ResultadoFinanceiro.Sucesso => Ok(resultado.Dados),
            ResultadoFinanceiro.Proibido => Forbid(),
            ResultadoFinanceiro.NaoEncontrado => NotFound(),
            _ => Conflict(new { codigo = "POLITICA_RENOVACAO_VERSAO_DESATUALIZADA" })
        };
    }

    public sealed record AlteracaoPolitica([Required, Range(0, 30)] int? ToleranciaDias,
        [Required] byte[] VersaoRegistro, [Required, StringLength(500)] string Motivo);
}
