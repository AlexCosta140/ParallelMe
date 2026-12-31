using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinaturas/{assinatura:guid}/renovacao/adicionais")]
public sealed class SelecaoAdicionaisRenovacaoController(SelecaoAdicionaisRenovacao selecoes) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(Guid assinatura, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await selecoes.ObterAsync(usuario, assinatura, ct) is { } selecao ? Ok(selecao) : NotFound();
    }

    [HttpGet("cotacao")]
    public async Task<IActionResult> Cotar(Guid assinatura, CancellationToken ct) =>
        Identificar(out var usuario) ? Responder(await selecoes.CotarAsync(usuario, assinatura, ct)) : Unauthorized();

    [HttpPut]
    public async Task<IActionResult> Salvar(Guid assinatura, SelecionarAdicionais dados, CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await selecoes.SalvarAsync(usuario, assinatura, dados.Vagas, dados.PacoteEspacoId, dados.Versao, ct))
            : Unauthorized();

    [HttpDelete]
    public async Task<IActionResult> Limpar(Guid assinatura, [Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "ADICIONAIS_VERSAO_INVALIDA" });
        return Responder(await selecoes.SalvarAsync(usuario, assinatura, 0, null, bytes, ct));
    }

    private IActionResult Responder<T>(ResultadoRenovacao<T> resultado) => resultado.Resultado switch
    {
        ResultadoFinanceiro.Sucesso => Ok(resultado.Dados),
        ResultadoFinanceiro.NaoEncontrado => NotFound(),
        _ => Conflict(new { codigo = "ADICIONAIS_SELECAO_OU_CATALOGO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record SelecionarAdicionais([Range(0, 50)] int Vagas,
        [Range(1, int.MaxValue)] int? PacoteEspacoId, [MinLength(8), MaxLength(8)] byte[]? Versao);
}
