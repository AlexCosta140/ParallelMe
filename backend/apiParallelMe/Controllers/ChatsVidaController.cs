using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/chats")]
public sealed class ChatsVidaController(ChatsVida chats) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Responder(await chats.ListarAsync(usuario, vidaId, pagina, ct)) : Unauthorized();

    [HttpPost]
    [EnableRateLimiting("EscritaChatVida")]
    public async Task<IActionResult> Criar(Guid vidaId, CriarChatRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CHAT_CHAVE_OBRIGATORIA" });
        var titulo = string.IsNullOrWhiteSpace(dados.Titulo) ? null : dados.Titulo.Trim();
        var (resultado, id) = await chats.CriarAsync(usuario, vidaId, dados.Idempotencia, dados.Tipo, titulo, dados.Destinatarios, ct);
        return resultado == ResultadoChat.Sucesso
            ? CreatedAtAction(nameof(Obter), new { vidaId, chatId = id }, new { chatId = id })
            : Responder(resultado);
    }

    [HttpGet("{chatId:guid}")]
    public async Task<IActionResult> Obter(Guid vidaId, Guid chatId, CancellationToken ct)
        => Identificar(out var usuario) ? Responder(await chats.ObterAsync(usuario, vidaId, chatId, ct)) : Unauthorized();

    [HttpGet("{chatId:guid}/mensagens")]
    public async Task<IActionResult> Mensagens(Guid vidaId, Guid chatId, long? antesDe, long? depoisDe, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (antesDe is <= 0 || depoisDe is < 0 || (antesDe.HasValue && depoisDe.HasValue))
            return BadRequest(new { codigo = "CHAT_CURSOR_INVALIDO" });
        return Responder(await chats.MensagensAsync(usuario, vidaId, chatId, antesDe, depoisDe, ct));
    }

    [HttpPut("{chatId:guid}/leitura")]
    [EnableRateLimiting("EscritaChatVida")]
    public async Task<IActionResult> MarcarLeitura(Guid vidaId, Guid chatId, LeituraChatRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.MensagemId <= 0)
            return BadRequest(new { codigo = "CHAT_CURSOR_INVALIDO" });
        return Responder(await chats.MarcarLeituraAsync(usuario, vidaId, chatId, dados.MensagemId, ct));
    }

    [HttpPost("{chatId:guid}/mensagens")]
    [EnableRateLimiting("EscritaChatVida")]
    public async Task<IActionResult> Enviar(Guid vidaId, Guid chatId, EnviarMensagemRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CHAT_CHAVE_OBRIGATORIA" });
        var (resultado, mensagem) = await chats.EnviarAsync(usuario, vidaId, chatId, dados.Idempotencia, dados.Texto.Trim(), ct);
        return resultado == ResultadoChat.Sucesso ? Ok(mensagem) : Responder(resultado);
    }

    [HttpPut("{chatId:guid}/membros/{usuarioId:guid}")]
    [EnableRateLimiting("EscritaChatVida")]
    public async Task<IActionResult> AlterarMembro(Guid vidaId, Guid chatId, Guid usuarioId, AlterarMembroRequest dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await chats.AlterarMembroAsync(usuario, vidaId, chatId, usuarioId, dados.Incluir == true, ct))
            : Unauthorized();

    [HttpDelete("{chatId:guid}/membros/eu")]
    public async Task<IActionResult> Sair(Guid vidaId, Guid chatId, CancellationToken ct)
        => Identificar(out var usuario) ? Responder(await chats.SairAsync(usuario, vidaId, chatId, ct)) : Unauthorized();

    private IActionResult Responder(object? dados) => dados is null ? NotFound() : Ok(dados);

    private IActionResult Responder(ResultadoChat resultado) => resultado switch
    {
        ResultadoChat.Sucesso => NoContent(),
        ResultadoChat.NaoEncontrado => NotFound(),
        ResultadoChat.Proibido => Forbid(),
        ResultadoChat.ParticipantesInvalidos => BadRequest(new { codigo = "CHAT_DADOS_INVALIDOS" }),
        ResultadoChat.Conflito => Conflict(new { codigo = "CHAT_ESTADO_INCOMPATIVEL" }),
        _ => throw new InvalidOperationException("Resultado do chat desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CriarChatRequest(Guid Idempotencia, [Required, RegularExpression("DIRETO|GRUPO")] string Tipo,
        [StringLength(120)] string? Titulo, [Required, MinLength(1), MaxLength(29)] Guid[] Destinatarios);
    public sealed record EnviarMensagemRequest(Guid Idempotencia, [Required, StringLength(4000)] string Texto);
    public sealed record LeituraChatRequest(long MensagemId);
    public sealed record AlterarMembroRequest([Required] bool? Incluir);
}
