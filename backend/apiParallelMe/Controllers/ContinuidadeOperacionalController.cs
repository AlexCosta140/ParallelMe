using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/continuidade")]
public sealed class ContinuidadeOperacionalController(ContinuidadeOperacional continuidade) : ControllerBase
{
    private const string Escopos = "BANCO|ARQUIVOS";

    [HttpGet("backups")]
    public Task<IActionResult> Listar([RegularExpression(Escopos)] string? escopo,
        [RegularExpression("CONCLUIDO|FALHOU")] string? resultado, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => continuidade.ListarAsync(u, escopo, resultado, pagina, ct));

    [HttpGet("backups/{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => Executar(u => continuidade.ObterAsync(u, id, ct));

    [HttpPost("backups")]
    public Task<IActionResult> Registrar(RegistrarBackup dados, CancellationToken ct)
        => Executar(u => continuidade.RegistrarAsync(u, dados.Escopo, dados.Resultado, dados.InicioEm!.Value, dados.FimEm!.Value,
                dados.PontoRecuperacaoEm, dados.EvidenciaId, ct),
            backup => CreatedAtAction(nameof(Obter), new { id = backup.BackupId }, backup));

    [HttpGet("backups/{backupId:guid}/ensaios")]
    public Task<IActionResult> ListarEnsaios(Guid backupId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => continuidade.EnsaiosBackupAsync(u, backupId, pagina, ct));

    [HttpGet("backups/{backupId:guid}/ensaios/{id:guid}")]
    public Task<IActionResult> ObterEnsaio(Guid backupId, Guid id, CancellationToken ct)
        => Executar(u => continuidade.ObterEnsaioAsync(u, backupId, id, ct));

    [HttpPost("backups/{backupId:guid}/ensaios")]
    public Task<IActionResult> Iniciar(Guid backupId, IniciarEnsaio dados, CancellationToken ct)
        => Executar(u => continuidade.IniciarAsync(u, backupId, dados.EnsaioId, dados.IncidenteSimuladoEm!.Value, dados.InicioEm!.Value, ct),
            ensaio => CreatedAtAction(nameof(ObterEnsaio), new { backupId, id = ensaio.EnsaioId }, ensaio));

    [HttpPut("backups/{backupId:guid}/ensaios/{id:guid}/resultado")]
    public Task<IActionResult> Concluir(Guid backupId, Guid id, ConcluirEnsaio dados, CancellationToken ct)
        => Executar(u => continuidade.ConcluirAsync(u, backupId, id, dados.Resultado, dados.FimEm!.Value, dados.EvidenciaId, dados.VersaoRegistro, ct));

    [HttpGet("ensaios/pendentes")]
    public Task<IActionResult> Pendentes([RegularExpression(Escopos)] string? escopo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => continuidade.PendentesAsync(u, escopo, pagina, ct));

    [HttpGet("pontos-de-recuperacao")]
    public Task<IActionResult> Pontos(CancellationToken ct)
        => Executar(u => continuidade.PontosAsync(u, ct));

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => Executar(u => continuidade.ResumoAsync(u, ct));

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoContinuidade<T>>> acao,
        Func<T, IActionResult>? sucesso = null)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Status switch
        {
            StatusContinuidade.Sucesso => sucesso is null ? Ok(resultado.Dados) : sucesso(resultado.Dados!),
            StatusContinuidade.Proibido => Forbid(),
            StatusContinuidade.Ausente => NotFound(),
            StatusContinuidade.Invalido => BadRequest(new { codigo = "REGISTRO_CONTINUIDADE_INVALIDO" }),
            StatusContinuidade.Conflito => Conflict(new { codigo = "REGISTRO_CONTINUIDADE_CONFLITO" }),
            _ => throw new InvalidOperationException("Resultado de continuidade desconhecido.")
        };
    }

    public sealed record RegistrarBackup([Required, RegularExpression(Escopos)] string Escopo,
        [Required, RegularExpression("CONCLUIDO|FALHOU")] string Resultado,
        [Required] DateTimeOffset? InicioEm, [Required] DateTimeOffset? FimEm, DateTimeOffset? PontoRecuperacaoEm, Guid EvidenciaId);

    public sealed record IniciarEnsaio(Guid EnsaioId, [Required] DateTimeOffset? IncidenteSimuladoEm,
        [Required] DateTimeOffset? InicioEm);

    public sealed record ConcluirEnsaio([Required, RegularExpression("VERIFICADO|FALHOU")] string Resultado,
        [Required] DateTimeOffset? FimEm, Guid EvidenciaId, [Required] byte[] VersaoRegistro);
}
