using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vida:guid}/colecoes")]
public sealed class ColecoesPrivadasController(ColecoesPrivadas colecoes) : ControllerBase
{
    private const string Tipos = "historia|memoria";

    [HttpGet]
    public Task<IActionResult> Listar(Guid vida, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default, [StringLength(120)] string? nome = null, bool recentes = false) =>
        LerAsync(async u => await colecoes.VidaAcessivelAsync(u, vida, ct)
            ? await colecoes.ListarAsync(u, vida, pagina, ct, nome, recentes)
            : null);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid vida, Guid id, CancellationToken ct) =>
        LerAsync(u => colecoes.ObterAsync(u, vida, id, ct));

    [HttpPost]
    public async Task<IActionResult> Criar(Guid vida, CriarColecao dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var id = Guid.NewGuid();
        var resultado = await colecoes.CriarAsync(usuario, vida, id, dados.Nome.Trim(), dados.Descricao?.Trim(), ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(Obter), new { vida, id }, new { colecaoId = id })
            : Responder(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid vida, Guid id, EditarColecao dados, CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await colecoes.EditarAsync(usuario, vida, id, dados.Versao, dados.Nome.Trim(), dados.Descricao?.Trim(), ct))
            : Unauthorized();

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Excluir(Guid vida, Guid id, [FromQuery, Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "COLECAO_VERSAO_INVALIDA" });
        return Responder(await colecoes.ExcluirAsync(usuario, vida, id, bytes, ct));
    }

    [HttpGet("{id:guid}/itens")]
    public Task<IActionResult> Itens(Guid vida, Guid id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default, [RegularExpression(Tipos)] string? tipo = null) =>
        LerAsync(u => colecoes.ItensAsync(u, vida, id, pagina, ct, tipo));

    [HttpGet("{id:guid}/itens/{tipo}/{conteudo:guid}")]
    public Task<IActionResult> Item(Guid vida, Guid id, [RegularExpression(Tipos)] string tipo, Guid conteudo,
        CancellationToken ct) => LerAsync(u => colecoes.ItemAsync(u, vida, id, tipo, conteudo, ct));

    [HttpPut("{id:guid}/itens/{tipo}/{conteudo:guid}")]
    public async Task<IActionResult> Vincular(Guid vida, Guid id, [RegularExpression(Tipos)] string tipo, Guid conteudo,
        DadosItem dados, CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await colecoes.VincularAsync(usuario, vida, id, tipo, conteudo, dados.Ordem, ct,
                dados.PreservarOrdem, dados.OrdemEsperada))
            : Unauthorized();

    [HttpDelete("{id:guid}/itens/{tipo}/{conteudo:guid}")]
    public async Task<IActionResult> Remover(Guid vida, Guid id, [RegularExpression(Tipos)] string tipo, Guid conteudo,
        CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await colecoes.RemoverAsync(usuario, vida, id, tipo, conteudo, ct))
            : Unauthorized();

    [HttpGet("/api/vidas/{vida:guid}/conteudos/{tipo}/{conteudo:guid}/colecoes")]
    public Task<IActionResult> ColecoesDoItem(Guid vida, [RegularExpression(Tipos)] string tipo, Guid conteudo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        LerAsync(u => colecoes.ColecoesDoItemAsync(u, vida, tipo, conteudo, pagina, ct));

    private async Task<IActionResult> LerAsync<T>(Func<Guid, Task<T>> ler)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await ler(usuario);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        _ => Conflict(new { codigo = "COLECAO_LIMITE_NOME_OU_VERSAO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CriarColecao([Required, StringLength(120)] string Nome, [StringLength(500)] string? Descricao);
    public sealed record EditarColecao([Required, StringLength(120)] string Nome, [StringLength(500)] string? Descricao,
        [Required, MinLength(8), MaxLength(8)] byte[] Versao);
    public sealed record DadosItem([Range(0, 10000)] int Ordem,
        bool PreservarOrdem = false, [Range(0, 10000)] int? OrdemEsperada = null);
}
