using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Usuarios;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/agenda-pessoal")]
public sealed class AgendaPessoalController(AgendaPessoal agenda) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct) =>
        Identificar(out var usuario) ? Ok(await agenda.ListarAsync(usuario, ct)) : Unauthorized();

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var item = await agenda.ObterAsync(usuario, id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpPost]
    public async Task<IActionResult> Criar(NovoItemAgenda novo, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (novo.Id == Guid.Empty || Normalizar(novo.Dados) is not { } dados)
            return DadosInvalidos();

        var gravacao = await agenda.CriarAsync(usuario, novo.Id, dados, ct);
        return gravacao.Resultado == ResultadoAgenda.Sucesso
            ? CreatedAtAction(nameof(Obter), new { id = novo.Id }, gravacao.Item)
            : Responder(gravacao.Resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Alterar(Guid id, AlteracaoItemAgenda alteracao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (Normalizar(alteracao.Dados) is not { } dados)
            return DadosInvalidos();

        var gravacao = await agenda.AlterarAsync(usuario, id, alteracao.Versao, dados, ct);
        return gravacao.Resultado == ResultadoAgenda.Sucesso ? Ok(gravacao.Item) : Responder(gravacao.Resultado);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Excluir(Guid id, [FromQuery, Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return DadosInvalidos();

        return Responder(await agenda.ExcluirAsync(usuario, id, bytes, ct));
    }

    [HttpPut("{id:guid}/ocorrencias/{dia}/visto")]
    public async Task<IActionResult> MarcarVista(Guid id, DateOnly dia, ConfirmacaoAgenda confirmacao, CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await agenda.MarcarVistaAsync(usuario, id, confirmacao.Serie, dia, ct))
            : Unauthorized();

    private static DadosItemAgenda? Normalizar(EntradaAgenda dados)
    {
        var titulo = dados.Titulo.Trim();
        var anotacao = dados.Anotacao?.Trim() ?? "";
        if (titulo.Length == 0)
            return null;
        if (dados.DataInicial is not { } inicio)
            return dados.Horario is null && dados.Fuso is null && dados.Repeticao == "UNICA"
                ? new(titulo, anotacao, null, null, null, "UNICA") : null;

        if (inicio.Year is < 2000 or > 2099 || dados.Horario is not { } horario || horario.Ticks % TimeSpan.TicksPerMinute != 0 ||
            dados.Repeticao is not ("UNICA" or "DIARIA" or "MENSAL") || dados.Fuso is not { } fuso ||
            (fuso != "UTC" && !fuso.Contains('/')) || !TimeZoneInfo.TryFindSystemTimeZoneById(fuso, out _))
            return null;

        return new(titulo, anotacao, inicio, horario, fuso, dados.Repeticao);
    }

    private IActionResult Responder(ResultadoAgenda resultado) => resultado switch
    {
        ResultadoAgenda.Sucesso => NoContent(),
        ResultadoAgenda.NaoEncontrado => NotFound(),
        ResultadoAgenda.Limite => Conflict(new { mensagem = "Sua agenda já tem 250 itens. Exclua um para adicionar outro." }),
        ResultadoAgenda.Conflito => Conflict(new { mensagem = "O item mudou em outro aparelho. Atualize a agenda e tente novamente." }),
        _ => BadRequest(new { mensagem = "Confira a data. A repetição começa hoje ou depois, e o aviso só pode ser visto após o horário agendado." })
    };

    private IActionResult DadosInvalidos() => BadRequest(new { mensagem = "Confira o título, a data, a hora e o fuso do item." });

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record EntradaAgenda([Required, StringLength(120)] string Titulo, [StringLength(3000)] string? Anotacao,
        DateOnly? DataInicial, TimeOnly? Horario, [StringLength(100)] string? Fuso, [Required, StringLength(6)] string Repeticao);

    public sealed record NovoItemAgenda(Guid Id, [Required] EntradaAgenda Dados);
    public sealed record AlteracaoItemAgenda([Required, MinLength(8), MaxLength(8)] byte[] Versao, [Required] EntradaAgenda Dados);
    public sealed record ConfirmacaoAgenda(Guid Serie);
}
