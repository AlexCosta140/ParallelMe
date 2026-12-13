using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema")]
public sealed class GestaoAcessoAdministrativoController(IGestaoAcessoAdministrativo acesso) : ControllerBase
{
    public sealed record CriacaoPerfil(
        [Required, StringLength(60), RegularExpression("[A-Za-z0-9][A-Za-z0-9_.-]*")] string Codigo,
        [Required, StringLength(120)] string Nome,
        [StringLength(500)] string? Descricao);

    public sealed record EdicaoPerfil(
        [Required, StringLength(120)] string Nome,
        [StringLength(500)] string? Descricao);

    [HttpPost("perfis")]
    public Task<IActionResult> CriarPerfil(CriacaoPerfil dados, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.CriarPerfil, Codigo: dados.Codigo.ToUpperInvariant(),
            Nome: dados.Nome.Trim(), Descricao: dados.Descricao?.Trim()), ct);

    [HttpPut("perfis/{perfilId:guid}")]
    public Task<IActionResult> EditarPerfil(Guid perfilId, EdicaoPerfil dados, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.EditarPerfil, PerfilId: perfilId,
            Nome: dados.Nome.Trim(), Descricao: dados.Descricao?.Trim()), ct);

    [HttpPut("perfis/{perfilId:guid}/ativacao")]
    public Task<IActionResult> AtivarPerfil(Guid perfilId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.AtivarPerfil, PerfilId: perfilId), ct);

    [HttpDelete("perfis/{perfilId:guid}/ativacao")]
    public Task<IActionResult> DesativarPerfil(Guid perfilId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.DesativarPerfil, PerfilId: perfilId), ct);

    [HttpPut("perfis/{perfilId:guid}/permissoes/{permissaoId:guid}")]
    public Task<IActionResult> ConcederPermissao(Guid perfilId, Guid permissaoId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.ConcederPermissao, PerfilId: perfilId, PermissaoId: permissaoId), ct);

    [HttpDelete("perfis/{perfilId:guid}/permissoes/{permissaoId:guid}")]
    public Task<IActionResult> RemoverPermissao(Guid perfilId, Guid permissaoId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.RemoverPermissao, PerfilId: perfilId, PermissaoId: permissaoId), ct);

    [HttpPut("administradores/usuarios/{usuarioId:guid}")]
    public Task<IActionResult> CadastrarAdministrador(Guid usuarioId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.CadastrarAdministrador, UsuarioId: usuarioId), ct);

    [HttpDelete("administradores/{administradorId:guid}/ativacao")]
    public Task<IActionResult> RevogarAdministrador(Guid administradorId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.RevogarAdministrador, AdministradorId: administradorId), ct);

    [HttpPut("administradores/{administradorId:guid}/perfis/{perfilId:guid}")]
    public Task<IActionResult> AtribuirPerfil(Guid administradorId, Guid perfilId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.AtribuirPerfil, PerfilId: perfilId, AdministradorId: administradorId), ct);

    [HttpDelete("administradores/{administradorId:guid}/perfis/{perfilId:guid}")]
    public Task<IActionResult> RemoverPerfil(Guid administradorId, Guid perfilId, CancellationToken ct)
        => Executar(new(AcaoGestaoAcesso.RemoverPerfil, PerfilId: perfilId, AdministradorId: administradorId), ct);

    private async Task<IActionResult> Executar(AlteracaoAcesso alteracao, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();
        if (alteracao.PerfilId == Guid.Empty || alteracao.PermissaoId == Guid.Empty ||
            alteracao.AdministradorId == Guid.Empty || alteracao.UsuarioId == Guid.Empty)
            return BadRequest(new { codigo = "IDENTIFICADOR_INVALIDO" });

        var resultado = await acesso.ExecutarAsync(operador, alteracao, ct);
        switch (resultado.Status)
        {
            case StatusGestaoAcesso.Proibido:
                return Forbid();
            case StatusGestaoAcesso.NaoEncontrado:
                return NotFound(new { mensagem = resultado.Mensagem });
            case StatusGestaoAcesso.Conflito:
                return Conflict(new { mensagem = resultado.Mensagem });
            case StatusGestaoAcesso.Ocupado:
                Response.Headers.RetryAfter = "5";
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensagem = resultado.Mensagem });
        }

        return alteracao.Acao switch
        {
            AcaoGestaoAcesso.CriarPerfil => CreatedAtAction(nameof(ConsultasPainelAdministrativoController.Perfil),
                "ConsultasPainelAdministrativo", new { perfilId = resultado.Id }, new { perfilId = resultado.Id }),
            AcaoGestaoAcesso.CadastrarAdministrador => Ok(new { administradorId = resultado.Id }),
            _ => NoContent()
        };
    }
}
