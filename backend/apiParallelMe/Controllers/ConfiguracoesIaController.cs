using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/ia/configuracoes")]
public sealed class ConfiguracoesIaController(IConsultaAdministrativaIa consulta) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([RegularExpression("^[ABC]$")] string? plano, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var configuracoes = await consulta.ListarAsync(operador, plano, ct);
        return configuracoes is null ? Forbid() : Ok(configuracoes);
    }

    [HttpPut("{plano}/{funcao}")]
    public async Task<IActionResult> Editar([RegularExpression("^[ABC]$")] string plano,
        [StringLength(80)] string funcao, EditarConfiguracaoIa dados, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var (resultado, versao) = await consulta.EditarAsync(operador, plano, funcao, dados, ct);
        return resultado switch
        {
            ResultadoEdicaoIa.Sucesso => Ok(new { versaoConfiguracao = versao }),
            ResultadoEdicaoIa.Proibido => Forbid(),
            ResultadoEdicaoIa.Invalido => BadRequest(new { codigo = "IA_CONFIGURACAO_INVALIDA" }),
            ResultadoEdicaoIa.Conflito => Conflict(new { codigo = "IA_CONFIGURACAO_DESATUALIZADA", versaoAtual = versao }),
            _ => throw new InvalidOperationException("Resultado de configuração desconhecido.")
        };
    }

    [HttpGet("{plano}/{funcao}/historico")]
    public async Task<IActionResult> Historico([RegularExpression("^[ABC]$")] string plano,
        [StringLength(80)] string funcao, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var historico = await consulta.HistoricoAsync(operador, plano, funcao, pagina, ct);
        return historico is null ? Forbid() : Ok(historico);
    }
}
