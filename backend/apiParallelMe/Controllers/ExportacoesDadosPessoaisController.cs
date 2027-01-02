using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Privacidade;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/privacidade/exportacoes")]
public sealed class ExportacoesDadosPessoaisController(IExportacoesDadosPessoais exportacoes) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public async Task<IActionResult> Autorizar(CriarExportacaoDados dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();

        var criada = await exportacoes.AutorizarAsync(usuario, sessao, dados.SenhaAtual, ct);
        return criada is null ? Forbid() : CreatedAtAction(nameof(Obter), new { id = criada.ExportacaoId }, criada);
    }

    [HttpGet]
    public async Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario, out var sessao)
            ? Ok(await exportacoes.ListarAsync(usuario, sessao, pagina, ct)) : Unauthorized();

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();

        var item = await exportacoes.ObterAsync(usuario, sessao, id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revogar(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out _))
            return Unauthorized();

        return await exportacoes.RevogarAsync(usuario, id, ct) ? NoContent() : NotFound();
    }

    [HttpGet("{id:guid}/perfil")]
    public Task<IActionResult> Perfil(Guid id, CancellationToken ct)
        => Baixar(id, SecaoDadosPessoais.Perfil, 1, ct);

    [HttpGet("{id:guid}/aceites-e-consentimentos")]
    public Task<IActionResult> AceitesConsentimentos(Guid id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.AceitesConsentimentos, pagina, ct);

    [HttpGet("{id:guid}/historias")]
    public Task<IActionResult> Historias(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Historias, pagina, ct);

    [HttpGet("{id:guid}/memorias")]
    public Task<IActionResult> Memorias(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Memorias, pagina, ct);

    [HttpGet("{id:guid}/pagamentos")]
    public Task<IActionResult> Pagamentos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Pagamentos, pagina, ct);

    [HttpGet("{id:guid}/solicitacoes")]
    public Task<IActionResult> Solicitacoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Solicitacoes, pagina, ct);

    [HttpGet("{id:guid}/conversas")]
    public Task<IActionResult> Conversas(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Conversas, pagina, ct);

    [HttpGet("{id:guid}/suporte")]
    public Task<IActionResult> Suporte(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Suporte, pagina, ct);

    [HttpGet("{id:guid}/arquivos")]
    public Task<IActionResult> Arquivos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Arquivos, pagina, ct);

    [HttpGet("{id:guid}/chats")]
    public Task<IActionResult> Chats(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Chats, pagina, ct);

    [HttpGet("{id:guid}/comentarios")]
    public Task<IActionResult> Comentarios(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Comentarios, pagina, ct);

    [HttpGet("{id:guid}/notificacoes")]
    public Task<IActionResult> Notificacoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Notificacoes, pagina, ct);

    [HttpGet("{id:guid}/preferencias-notificacoes")]
    public Task<IActionResult> PreferenciasNotificacoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.PreferenciasNotificacoes, pagina, ct);

    [HttpGet("{id:guid}/preferencias-conta")]
    public Task<IActionResult> PreferenciasConta(Guid id, CancellationToken ct)
        => Baixar(id, SecaoDadosPessoais.PreferenciasConta, 1, ct);

    [HttpGet("{id:guid}/onboarding")]
    public Task<IActionResult> Onboarding(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Onboarding, pagina, ct);

    [HttpGet("{id:guid}/sessoes")]
    public Task<IActionResult> Sessoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Sessoes, pagina, ct);

    [HttpGet("{id:guid}/identidades-externas")]
    public Task<IActionResult> IdentidadesExternas(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.IdentidadesExternas, pagina, ct);

    [HttpGet("{id:guid}/assinatura")]
    public Task<IActionResult> Assinatura(Guid id, CancellationToken ct)
        => Baixar(id, SecaoDadosPessoais.Assinatura, 1, ct);

    [HttpGet("{id:guid}/creditos")]
    public Task<IActionResult> Creditos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Creditos, pagina, ct);

    [HttpGet("{id:guid}/armazenamento")]
    public Task<IActionResult> Armazenamento(Guid id, CancellationToken ct)
        => Baixar(id, SecaoDadosPessoais.Armazenamento, 1, ct);

    [HttpGet("{id:guid}/avatares")]
    public Task<IActionResult> Avatares(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Avatares, pagina, ct);

    [HttpGet("{id:guid}/missoes")]
    public Task<IActionResult> Missoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Missoes, pagina, ct);

    [HttpGet("{id:guid}/etapas-missoes")]
    public Task<IActionResult> EtapasMissoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.EtapasMissoes, pagina, ct);

    [HttpGet("{id:guid}/bifurcacoes")]
    public Task<IActionResult> Bifurcacoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Bifurcacoes, pagina, ct);

    [HttpGet("{id:guid}/alternativas")]
    public Task<IActionResult> Alternativas(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Alternativas, pagina, ct);

    [HttpGet("{id:guid}/colecoes")]
    public Task<IActionResult> Colecoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Colecoes, pagina, ct);

    [HttpGet("{id:guid}/itens-colecoes")]
    public Task<IActionResult> ItensColecoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.ItensColecoes, pagina, ct);

    [HttpGet("{id:guid}/historico-historias")]
    public Task<IActionResult> HistoricoHistorias(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.HistoricoHistorias, pagina, ct);

    [HttpGet("{id:guid}/historico-memorias")]
    public Task<IActionResult> HistoricoMemorias(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.HistoricoMemorias, pagina, ct);

    [HttpGet("{id:guid}/historico-bifurcacoes")]
    public Task<IActionResult> HistoricoBifurcacoes(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.HistoricoBifurcacoes, pagina, ct);

    [HttpGet("{id:guid}/historico-alternativas")]
    public Task<IActionResult> HistoricoAlternativas(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.HistoricoAlternativas, pagina, ct);

    [HttpGet("{id:guid}/marcos")]
    public Task<IActionResult> Marcos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.Marcos, pagina, ct);

    [HttpGet("{id:guid}/agenda-pessoal")]
    public Task<IActionResult> AgendaPessoal(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.AgendaPessoal, pagina, ct);

    [HttpGet("{id:guid}/avisos-vistos-agenda")]
    public Task<IActionResult> AvisosVistosAgenda(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Baixar(id, SecaoDadosPessoais.AvisosVistosAgenda, pagina, ct);

    private async Task<IActionResult> Baixar(Guid id, SecaoDadosPessoais secao, int pagina, CancellationToken ct)
    {
        if (!Identificar(out var usuario, out var sessao))
            return Unauthorized();

        var dados = await exportacoes.ExportarAsync(usuario, sessao, id, secao, pagina, ct);
        if (dados is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(JsonSerializer.SerializeToUtf8Bytes(dados, JsonSerializerOptions.Web),
            "application/json", $"parallelme-{dados.Secao}-{pagina}.json");
    }

    private bool Identificar(out Guid usuario, out Guid sessao)
    {
        var usuarioValido = Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
        return Guid.TryParse(User.FindFirst("sid")?.Value, out sessao) && sessao != Guid.Empty && usuarioValido;
    }
}
