using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Infrastructure.Repositories.Admin;
using static ParallelMe.Application.DTOs.Admin.ResultadoParametroAdministrativo;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/configuracoes-operacionais/complexidade-senha")]
public sealed class ComplexidadeSenhaController(ComplexidadeSenha complexidade) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Consultar(CancellationToken ct)
        => Executar(u => complexidade.ConsultarAsync(u, ct));

    [HttpPut]
    public Task<IActionResult> Atualizar(Alteracao dados, CancellationToken ct)
        => Executar(u => complexidade.AtualizarAsync(u, dados.Modo, dados.Versoes, dados.Motivo, ct));

    [HttpGet("historico")]
    public Task<IActionResult> Historico([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => complexidade.HistoricoAsync(u, pagina, ct));

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoConfiguracao<T>>> acao)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Resultado switch
        {
            Sucesso => Ok(resultado.Dados),
            Proibido => Forbid(),
            Invalido => BadRequest(new { codigo = "CONFIGURACAO_VALORES_INVALIDOS" }),
            Conflito => Conflict(new { codigo = "CONFIGURACAO_VERSAO_DESATUALIZADA_OU_INDISPONIVEL" }),
            _ => throw new InvalidOperationException("Resultado de complexidade de senha inesperado.")
        };
    }

    public sealed record Alteracao([Required] string Modo, [Required] Dictionary<string, byte[]> Versoes,
        [Required, StringLength(500, MinimumLength = 10)] string Motivo);
}
