using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace apiParallelMe.Controllers;

public sealed partial class ConsultasPainelAdministrativoController
{
    [HttpGet("perfis/{perfilId:guid}")]
    public Task<IActionResult> Perfil(Guid perfilId, CancellationToken ct)
        => ConsultarItem(usuario => acesso.ListarPerfisAsync(usuario, true, 1, ct, perfilId: perfilId));

    [HttpGet("permissoes/{permissaoId:guid}")]
    public Task<IActionResult> Permissao(Guid permissaoId, CancellationToken ct)
        => ConsultarItem(usuario => acesso.ListarCatalogoAsync(usuario, null, true, 1, ct, permissaoId));

    [HttpGet("administradores/{administradorId:guid}")]
    public Task<IActionResult> Administrador(Guid administradorId, CancellationToken ct)
        => ConsultarItem(usuario => acesso.ListarAdministradoresAsync(usuario, true, 1, ct, administradorId));

    [HttpGet("auditoria/{eventoId:long:min(1)}")]
    public Task<IActionResult> Evento(long eventoId, CancellationToken ct)
        => ConsultarItem(usuario => acesso.ListarAuditoriaAsync(usuario, null, null, null, null, 1, ct, eventoId));

    [HttpGet("permissoes/{permissaoId:guid}/perfis")]
    public Task<IActionResult> PerfisDaPermissao(Guid permissaoId, bool incluirInativos = false,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(usuario => acesso.ListarPerfisAsync(usuario, incluirInativos, pagina, ct, permissaoId: permissaoId));

    [HttpGet("perfis/{perfilId:guid}/administradores")]
    public Task<IActionResult> AdministradoresDoPerfil(Guid perfilId, bool incluirInativos = false,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(usuario => acesso.ListarAdministradoresAsync(usuario, incluirInativos, pagina, ct, perfilId: perfilId));

    [HttpGet("administradores/{administradorId:guid}/permissoes")]
    public async Task<IActionResult> PermissoesDoAdministrador(Guid administradorId, CancellationToken ct)
    {
        if (!IdentificarOperador(out var usuario))
            return Unauthorized();

        var (autorizado, permissoes) = await acesso.PermissoesDoAdministradorAsync(usuario, administradorId, ct);
        if (!autorizado)
            return Forbid();

        return permissoes is null ? NotFound() : Ok(permissoes);
    }

    [HttpGet("permissoes/modulos")]
    public Task<IActionResult> ModulosComPermissoes(CancellationToken ct)
        => Consultar(usuario => acesso.ResumirCatalogoPorModuloAsync(usuario, ct));

    [HttpGet("auditoria/resumo/modulos")]
    public Task<IActionResult> EventosPorModulo(DateOnly? de, DateOnly? ate,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarResumo(false, null, de, ate, pagina, ct);

    [HttpGet("auditoria/resumo/acoes")]
    public Task<IActionResult> EventosPorAcao([StringLength(80)] string? modulo, DateOnly? de, DateOnly? ate,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarResumo(true, modulo?.Trim(), de, ate, pagina, ct);

    private Task<IActionResult> ConsultarResumo(bool agruparPorAcao, string? modulo, DateOnly? de, DateOnly? ate,
        int pagina, CancellationToken ct)
        => de > ate
            ? Task.FromResult<IActionResult>(BadRequest(new { codigo = "AUDITORIA_PERIODO_INVALIDO" }))
            : Consultar(usuario => acesso.ResumirAuditoriaAsync(usuario, agruparPorAcao, modulo, de, ate, pagina, ct));

    private async Task<IActionResult> ConsultarItem<T>(Func<Guid, Task<IReadOnlyList<T>?>> consulta)
    {
        if (!IdentificarOperador(out var usuario))
            return Unauthorized();

        var itens = await consulta(usuario);
        if (itens is null)
            return Forbid();

        return itens.Count == 0 ? NotFound() : Ok(itens[0]);
    }

    private bool IdentificarOperador(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
