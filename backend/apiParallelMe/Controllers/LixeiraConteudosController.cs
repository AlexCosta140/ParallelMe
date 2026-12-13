using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Infrastructure.Repositories.Vidas.TipoConteudoLixeira;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vida:guid}")]
public sealed class LixeiraConteudosController(LixeiraConteudos lixeira) : ControllerBase
{
    [HttpGet("historias/lixeira")]
    public Task<IActionResult> Historias(Guid vida, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        LerAsync(vida, u => lixeira.ListarAsync(u, vida, Historia, pagina, ct), ct);

    [HttpGet("historias/lixeira/{id:guid}")]
    public Task<IActionResult> HistoriaExcluida(Guid vida, Guid id, CancellationToken ct) =>
        LerAsync(vida, u => lixeira.ObterAsync(u, vida, Historia, id, ct), ct);

    [HttpDelete("historias/{id:guid}")]
    public Task<IActionResult> ExcluirHistoria(Guid vida, Guid id, [FromQuery, Required] string versao,
        [FromServices] IParametroSistemaService parametros, CancellationToken ct) =>
        AlterarAsync(vida, id, Historia, versao, parametros, ct);

    [HttpPut("historias/lixeira/{id:guid}")]
    public Task<IActionResult> RestaurarHistoria(Guid vida, Guid id, RestaurarConteudo dados, CancellationToken ct) =>
        RestaurarAsync(vida, id, Historia, dados.VersaoRegistro, ct);

    [HttpGet("memorias/lixeira")]
    public Task<IActionResult> Memorias(Guid vida, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        LerAsync(vida, u => lixeira.ListarAsync(u, vida, Memoria, pagina, ct), ct);

    [HttpGet("memorias/lixeira/{id:guid}")]
    public Task<IActionResult> MemoriaExcluida(Guid vida, Guid id, CancellationToken ct) =>
        LerAsync(vida, u => lixeira.ObterAsync(u, vida, Memoria, id, ct), ct);

    [HttpDelete("memorias/{id:guid}")]
    public Task<IActionResult> ExcluirMemoria(Guid vida, Guid id, [FromQuery, Required] string versao,
        [FromServices] IParametroSistemaService parametros, CancellationToken ct) =>
        AlterarAsync(vida, id, Memoria, versao, parametros, ct);

    [HttpPut("memorias/lixeira/{id:guid}")]
    public Task<IActionResult> RestaurarMemoria(Guid vida, Guid id, RestaurarConteudo dados, CancellationToken ct) =>
        RestaurarAsync(vida, id, Memoria, dados.VersaoRegistro, ct);

    [HttpGet("lixeira/conteudos/resumo")]
    public Task<IActionResult> Resumo(Guid vida, CancellationToken ct) =>
        LerAsync(vida, u => lixeira.ResumoAsync(u, vida, ct), ct);

    private async Task<IActionResult> AlterarAsync(Guid vida, Guid id, TipoConteudoLixeira tipo, string versao,
        IParametroSistemaService parametros, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "CONTEUDO_VERSAO_INVALIDA" });

        const string chave = "ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS";
        var dias = (await parametros.ObterObrigatoriosAsync([chave], ct)).ObterInteiro(chave);
        return Responder(await lixeira.AlterarAsync(usuario, vida, tipo, id, bytes, dias, ct));
    }

    private async Task<IActionResult> RestaurarAsync(Guid vida, Guid id, TipoConteudoLixeira tipo, byte[] versao, CancellationToken ct) =>
        Identificar(out var usuario) ? Responder(await lixeira.AlterarAsync(usuario, vida, tipo, id, versao, null, ct)) : Unauthorized();

    private async Task<IActionResult> LerAsync<T>(Guid vida, Func<Guid, Task<T>> ler, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (!await lixeira.AcessivelAsync(usuario, vida, ct))
            return NotFound();
        var dados = await ler(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        ResultadoDecisao.TransicaoInvalida => StatusCode(503, new { codigo = "LIXEIRA_PRAZO_INVALIDO" }),
        _ => Conflict(new { codigo = "CONTEUDO_ESTADO_OU_VERSAO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record RestaurarConteudo([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
}
