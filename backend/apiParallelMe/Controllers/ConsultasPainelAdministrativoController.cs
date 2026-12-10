using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema")]
public sealed class ConsultasPainelAdministrativoController(IConsultaAcessoAdministrativo acesso) : ControllerBase
{
    [HttpGet("permissoes")]
    public Task<IActionResult> Permissoes([StringLength(60)] string? modulo, bool incluirInativas = false,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(usuario => acesso.ListarCatalogoAsync(usuario, modulo?.Trim(), incluirInativas, pagina, ct));

    [HttpGet("administradores")]
    public Task<IActionResult> Administradores(bool incluirInativos = false, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => Consultar(usuario => acesso.ListarAdministradoresAsync(usuario, incluirInativos, pagina, ct));

    [HttpGet("auditoria")]
    public Task<IActionResult> Auditoria([StringLength(80)] string? modulo, Guid? operadorUsuarioId,
        DateOnly? de, DateOnly? ate, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => de > ate
            ? Task.FromResult<IActionResult>(BadRequest(new { codigo = "AUDITORIA_PERIODO_INVALIDO" }))
            : Consultar(usuario => acesso.ListarAuditoriaAsync(usuario, modulo?.Trim(), operadorUsuarioId, de, ate, pagina, ct));

    private async Task<IActionResult> Consultar<T>(Func<Guid, Task<IReadOnlyList<T>?>> consulta)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        var itens = await consulta(usuario);
        return itens is null ? Forbid() : Ok(itens);
    }
}
