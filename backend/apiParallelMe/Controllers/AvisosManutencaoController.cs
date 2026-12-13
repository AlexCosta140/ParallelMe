using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/manutencoes")]
public sealed class AvisosManutencaoController(AvisosManutencao avisos) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("/api/status/manutencoes")]
    public async Task<IActionResult> Publicos(CancellationToken ct)
        => Ok(await avisos.PublicosAsync(ct));

    [HttpGet]
    public Task<IActionResult> Listar([RegularExpression("RASCUNHO|PUBLICADO|CANCELADO")] string? estado,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => avisos.ListarAsync(u, estado, pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => Executar(u => avisos.ObterAsync(u, id, ct));

    [HttpPost]
    public Task<IActionResult> Criar(CriarAviso dados, CancellationToken ct)
        => Executar(u => avisos.GravarAsync(u, null, null, dados.Conteudo.Converter(), null, dados.Motivo, ct),
            aviso => CreatedAtAction(nameof(Obter), new { id = aviso.AvisoId }, aviso));

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Editar(Guid id, EditarAviso dados, CancellationToken ct)
        => Executar(u => avisos.GravarAsync(u, id, dados.VersaoRegistro, dados.Conteudo.Converter(), null, dados.Motivo, ct));

    [HttpPatch("{id:guid}/estado")]
    public Task<IActionResult> Estado(Guid id, AlterarEstado dados, CancellationToken ct)
        => Executar(u => avisos.GravarAsync(u, id, dados.VersaoRegistro, null, dados.Estado, dados.Motivo, ct));

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<(StatusAviso Status, T? Dados)>> acao,
        Func<T, IActionResult>? sucesso = null) where T : class
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var (status, dados) = await acao(usuario);
        return status switch
        {
            StatusAviso.Sucesso => sucesso is null ? Ok(dados) : sucesso(dados!),
            StatusAviso.Proibido => Forbid(),
            StatusAviso.Ausente => NotFound(),
            StatusAviso.Invalido => BadRequest(new { codigo = "AVISO_MANUTENCAO_INVALIDO" }),
            StatusAviso.Conflito => Conflict(new { codigo = "AVISO_MANUTENCAO_ESTADO_OU_VERSAO" }),
            _ => throw new InvalidOperationException("Resultado de aviso desconhecido.")
        };
    }

    public sealed record Conteudo([Required, StringLength(200)] string Titulo,
        [Required, StringLength(2000)] string Mensagem, DateTimeOffset InicioEm, DateTimeOffset FimEm)
    {
        public ConteudoAviso Converter() => new(Titulo, Mensagem, InicioEm, FimEm);
    }
    public sealed record CriarAviso([Required] Conteudo Conteudo, [Required, StringLength(500, MinimumLength = 10)] string Motivo);
    public sealed record EditarAviso([Required] Conteudo Conteudo, [Required] byte[] VersaoRegistro,
        [Required, StringLength(500, MinimumLength = 10)] string Motivo);
    public sealed record AlterarEstado([Required, RegularExpression("PUBLICADO|CANCELADO")] string Estado,
        [Required] byte[] VersaoRegistro, [Required, StringLength(500, MinimumLength = 10)] string Motivo);
}
