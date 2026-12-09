using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
namespace apiParallelMe.Controllers;
[ApiController]
[Authorize]
[Route("api/vidas/categorias")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CategoriaVidaController(ICategoriaVidaService service) : ControllerBase
{
 private bool Usuario(out Guid id) => Guid.TryParse(User.FindFirst("sub")?.Value, out id) && id != Guid.Empty;
 [HttpGet]
 public async Task<IActionResult> Listar([FromQuery] bool incluirInativas = false, CancellationToken ct = default)
 {
  if (!Usuario(out var uid)) return Unauthorized();
  var dados = await service.ListarAsync(uid, incluirInativas, ct);
  return dados is null ? NotFound() : Ok(dados);
 }
 [HttpGet("{id:guid}")]
 public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
 {
  if (!Usuario(out var uid)) return Unauthorized();
  var dados = await service.ObterAsync(uid, id, ct);
  return dados is null ? NotFound() : Ok(dados);
 }
 [HttpPost]
 public Task<IActionResult> Criar([FromBody] CategoriaVidaRequest dados, CancellationToken ct) => Aplicar(Guid.Empty, OperacaoCategoria.Criar, dados, ct);
 [HttpPut("{id:guid}")]
 public Task<IActionResult> Editar(Guid id, [FromBody] CategoriaVidaRequest dados, CancellationToken ct) => Aplicar(id, OperacaoCategoria.Editar, dados, ct);
 [HttpDelete("{id:guid}")]
 public Task<IActionResult> Desativar(Guid id, CancellationToken ct) => Aplicar(id, OperacaoCategoria.Desativar, null, ct);
 [HttpPost("{id:guid}/reativar")]
 public Task<IActionResult> Reativar(Guid id, CancellationToken ct) => Aplicar(id, OperacaoCategoria.Reativar, null, ct);
 private async Task<IActionResult> Aplicar(Guid id, OperacaoCategoria op, CategoriaVidaRequest? dados, CancellationToken ct)
 {
  if (!Usuario(out var uid)) return Unauthorized();
  var r = await service.AplicarAsync(uid, id, op, dados, ct);
  return r.Status switch
  {
   StatusOperacaoCategoria.Sucesso when op == OperacaoCategoria.Criar => r.Id is Guid criado && criado != Guid.Empty
    ? CreatedAtAction(nameof(Obter), new { id = criado }, new { categoriaVidaId = criado })
    : throw new InvalidOperationException("Resultado sem identificador válido."),
   StatusOperacaoCategoria.Sucesso => NoContent(),
   StatusOperacaoCategoria.NaoEncontrado => NotFound(),
   StatusOperacaoCategoria.ConflitoNome => Conflict(new { codigo = "CATEGORIA_NOME_DUPLICADO" }),
   StatusOperacaoCategoria.LimiteAtingido => Conflict(new { codigo = "CATEGORIA_LIMITE_ATINGIDO" }),
   _ => throw new InvalidOperationException("Resultado desconhecido.")
  };
 }
}
