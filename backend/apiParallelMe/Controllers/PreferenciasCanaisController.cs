using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Notificacoes;

namespace apiParallelMe.Controllers;

[Route("api/notificacoes/preferencias/app")]
public sealed class PreferenciasAppController(PreferenciasCanais preferencias) : PreferenciasCanaisController(preferencias, "APP")
{
}

[Route("api/notificacoes/preferencias/push")]
public sealed class PreferenciasPushController(PreferenciasCanais preferencias) : PreferenciasCanaisController(preferencias, "PUSH")
{
}

[Route("api/notificacoes/preferencias/email")]
public sealed class PreferenciasEmailController(PreferenciasCanais preferencias) : PreferenciasCanaisController(preferencias, "EMAIL")
{
}

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class PreferenciasCanaisController(PreferenciasCanais preferencias, string canal) : ControllerBase
{
    [HttpGet("tipos")]
    public Task<IActionResult> Tipos([StringLength(40)] string? categoria, bool? efetiva,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => preferencias.TiposAsync(u, canal, categoria, efetiva, pagina, ct));

    [HttpGet("tipos/{tipo}")]
    public Task<IActionResult> Tipo([StringLength(80)] string tipo, CancellationToken ct)
        => ConsultarAsync(u => preferencias.TipoAsync(u, canal, tipo, ct));

    [HttpGet("categorias")]
    public Task<IActionResult> Categorias([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(u => preferencias.CategoriasAsync(u, canal, pagina, ct));

    [HttpGet("categorias/{categoria}")]
    public Task<IActionResult> Categoria([StringLength(40)] string categoria, CancellationToken ct)
        => ConsultarAsync(u => preferencias.CategoriaAsync(u, canal, categoria, ct));

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => ConsultarAsync(u => preferencias.ResumoAsync(u, canal, ct));

    [HttpGet("historico")]
    public Task<IActionResult> Historico([StringLength(80)] string? tipo, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => ConsultarAsync(u => preferencias.HistoricoAsync(u, canal, tipo, pagina, ct));

    [HttpPut("tipos/{tipo}")]
    public Task<IActionResult> AlterarTipo([StringLength(80)] string tipo, PreferenciaRequest dados, CancellationToken ct)
        => AlterarAsync(tipo, null, dados.Habilitada, ct);

    [HttpDelete("tipos/{tipo}")]
    public Task<IActionResult> RestaurarTipo([StringLength(80)] string tipo, CancellationToken ct)
        => AlterarAsync(tipo, null, null, ct);

    [HttpPut("categorias/{categoria}")]
    public Task<IActionResult> AlterarCategoria([StringLength(40)] string categoria, PreferenciaRequest dados, CancellationToken ct)
        => AlterarAsync(null, categoria, dados.Habilitada, ct);

    [HttpDelete("categorias/{categoria}")]
    public Task<IActionResult> RestaurarCategoria([StringLength(40)] string categoria, CancellationToken ct)
        => AlterarAsync(null, categoria, null, ct);

    private async Task<IActionResult> ConsultarAsync<T>(Func<Guid, Task<T>> consultar)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await consultar(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private async Task<IActionResult> AlterarAsync(string? tipo, string? categoria, bool? habilitada, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await preferencias.AlterarAsync(usuario, canal, tipo, categoria, habilitada, ct);
        return resultado.Resultado switch
        {
            0 => Ok(new { resultado.Alteradas }),
            -1 => NotFound(),
            -2 => Conflict(new { codigo = "NOTIFICACAO_PREFERENCIA_NAO_EDITAVEL" }),
            _ => throw new InvalidOperationException("Resultado de preferência desconhecido.")
        };
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record PreferenciaRequest([Required] bool? Habilitada);
}
