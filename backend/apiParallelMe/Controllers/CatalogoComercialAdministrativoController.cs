using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using static ParallelMe.Application.Abstractions.Admin.StatusCatalogoComercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/comercial")]
public sealed class CatalogoComercialAdministrativoController(ICatalogoComercialAdministrativo catalogo) : ControllerBase
{
    [HttpGet("planos")]
    public Task<IActionResult> Planos(CancellationToken ct) => Executar(u => catalogo.PlanosAsync(u, ct));

    [HttpGet("planos/{id:guid}")]
    public Task<IActionResult> Plano(Guid id, CancellationToken ct) => Executar(u => catalogo.PlanoAsync(u, id, ct));

    [HttpPut("planos/{id:guid}")]
    public Task<IActionResult> EditarPlano(Guid id, EditarPlanoComercial dados, CancellationToken ct)
        => Executar(u => catalogo.EditarPlanoAsync(u, id, dados, ct));

    [HttpPut("planos/{id:guid}/venda")]
    public Task<IActionResult> AlterarVenda(Guid id, AlterarVendaPlano dados, CancellationToken ct)
        => Executar(u => catalogo.AlterarVendaAsync(u, id, dados, ct));

    [HttpGet("creditos/pacotes")]
    public Task<IActionResult> Creditos(Guid? id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => catalogo.CreditosAsync(u, id, pagina, ct));

    [HttpPost("creditos/pacotes")]
    public Task<IActionResult> CriarCredito(DadosPacoteCredito dados, CancellationToken ct)
        => Executar(u => catalogo.SalvarCreditosAsync(u, null, dados, ct),
            resultado => CreatedAtAction(nameof(Creditos), new { id = resultado.PacoteCreditoId }, resultado));

    [HttpPut("creditos/pacotes/{id:guid}")]
    public Task<IActionResult> EditarCredito(Guid id, DadosPacoteCredito dados, CancellationToken ct)
        => Executar(u => catalogo.SalvarCreditosAsync(u, id, dados, ct));

    [HttpGet("armazenamento/pacotes")]
    public Task<IActionResult> Espaco([Range(1, int.MaxValue)] int? id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => Executar(u => catalogo.EspacoAsync(u, id, pagina, ct));

    [HttpPost("armazenamento/pacotes")]
    public Task<IActionResult> CriarEspaco(CriarPacoteEspaco dados, CancellationToken ct)
        => Executar(u => catalogo.CriarEspacoAsync(u, dados, ct),
            resultado => CreatedAtAction(nameof(Espaco), new { id = resultado.PacoteEspacoId }, resultado));

    [HttpPut("armazenamento/pacotes/{id:int:min(1)}")]
    public Task<IActionResult> EditarEspaco(int id, EditarPacoteEspaco dados, CancellationToken ct)
        => Executar(u => catalogo.EditarEspacoAsync(u, id, dados, ct));

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoCatalogo<T>>> acao,
        Func<T, IActionResult>? sucesso = null) where T : class
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var resultado = await acao(operador);
        return resultado.Status switch
        {
            Sucesso => sucesso is null ? Ok(resultado.Dados) : sucesso(resultado.Dados!),
            Proibido => Forbid(),
            NaoEncontrado => NotFound(),
            Invalido => BadRequest(new { codigo = "CATALOGO_DADOS_INVALIDOS" }),
            Conflito => Conflict(new { codigo = "CATALOGO_CONFLITO" }),
            _ => throw new InvalidOperationException("Resultado comercial desconhecido.")
        };
    }
}
