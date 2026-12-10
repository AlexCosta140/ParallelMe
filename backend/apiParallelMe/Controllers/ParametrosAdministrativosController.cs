using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/parametros")]
public sealed class ParametrosAdministrativosController(IParametrosAdministrativos parametros) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        var itens = await parametros.ListarAsync(operador, ct);
        return itens is null ? Forbid() : Ok(itens);
    }

    [HttpPut("{chave}")]
    public async Task<IActionResult> Atualizar([StringLength(150)] string chave, AtualizarParametroAdministrativo dados,
        CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        return await parametros.AtualizarAsync(operador, chave, dados, ct) switch
        {
            ResultadoParametroAdministrativo.Sucesso => NoContent(),
            ResultadoParametroAdministrativo.Proibido => Forbid(),
            ResultadoParametroAdministrativo.NaoEncontrado => NotFound(),
            ResultadoParametroAdministrativo.Invalido => BadRequest(new { codigo = "PARAMETRO_VALOR_INVALIDO" }),
            ResultadoParametroAdministrativo.Conflito => Conflict(new { codigo = "PARAMETRO_VERSAO_DESATUALIZADA" }),
            _ => throw new InvalidOperationException("Resultado de atualização de parâmetro desconhecido.")
        };
    }

    private bool Identificar(out Guid operador) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;
}
