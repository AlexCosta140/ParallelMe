using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using static ParallelMe.Application.DTOs.Admin.ResultadoParametroAdministrativo;
using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/configuracoes-operacionais")]
public sealed class ConfiguracoesOperacionaisController(IConfiguracoesOperacionais configuracoes) : ControllerBase
{
    [HttpGet(ConfirmacaoEmail)]
    public Task<IActionResult> ConsultarConfirmacao(CancellationToken ct) => Consultar(ConfirmacaoEmail, ct);

    [HttpPut(ConfirmacaoEmail)]
    public Task<IActionResult> AtualizarConfirmacao(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(ConfirmacaoEmail, dados, ct);

    [HttpGet(RecuperacaoSenha)]
    public Task<IActionResult> ConsultarRecuperacao(CancellationToken ct) => Consultar(RecuperacaoSenha, ct);

    [HttpPut(RecuperacaoSenha)]
    public Task<IActionResult> AtualizarRecuperacao(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(RecuperacaoSenha, dados, ct);

    [HttpGet(ConvitesVida)]
    public Task<IActionResult> ConsultarConvites(CancellationToken ct) => Consultar(ConvitesVida, ct);

    [HttpPut(ConvitesVida)]
    public Task<IActionResult> AtualizarConvites(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(ConvitesVida, dados, ct);

    [HttpGet(RegrasVida)]
    public Task<IActionResult> ConsultarRegrasVida(CancellationToken ct) => Consultar(RegrasVida, ct);

    [HttpPut(RegrasVida)]
    public Task<IActionResult> AtualizarRegrasVida(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(RegrasVida, dados, ct);

    [HttpGet(ComprimentoSenha)]
    public Task<IActionResult> ConsultarComprimento(CancellationToken ct) => Consultar(ComprimentoSenha, ct);

    [HttpPut(ComprimentoSenha)]
    public Task<IActionResult> AtualizarComprimento(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(ComprimentoSenha, dados, ct);

    [HttpGet(HistoricoSenha)]
    public Task<IActionResult> ConsultarHistoricoSenha(CancellationToken ct) => Consultar(HistoricoSenha, ct);

    [HttpPut(HistoricoSenha)]
    public Task<IActionResult> AtualizarHistoricoSenha(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(HistoricoSenha, dados, ct);

    [HttpGet(VerificacaoSenha)]
    public Task<IActionResult> ConsultarVerificacao(CancellationToken ct) => Consultar(VerificacaoSenha, ct);

    [HttpPut(VerificacaoSenha)]
    public Task<IActionResult> AtualizarVerificacao(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(VerificacaoSenha, dados, ct);

    [HttpGet(BloqueioLogin)]
    public Task<IActionResult> ConsultarBloqueio(CancellationToken ct) => Consultar(BloqueioLogin, ct);

    [HttpPut(BloqueioLogin)]
    public Task<IActionResult> AtualizarBloqueio(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(BloqueioLogin, dados, ct);

    [HttpGet(DuracaoSessao)]
    public Task<IActionResult> ConsultarSessao(CancellationToken ct) => Consultar(DuracaoSessao, ct);

    [HttpPut(DuracaoSessao)]
    public Task<IActionResult> AtualizarSessao(AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => Atualizar(DuracaoSessao, dados, ct);

    [HttpGet("{grupo}/historico")]
    public Task<IActionResult> Historico([StringLength(40)] string grupo, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => Executar(u => configuracoes.HistoricoAsync(u, grupo, pagina, ct));

    [HttpPost("{grupo}/historico/{auditoriaId:long:min(1)}/restaurar")]
    public Task<IActionResult> Restaurar([StringLength(40)] string grupo, long auditoriaId, RestaurarConfiguracaoOperacional dados,
        CancellationToken ct)
    {
        if (dados.Parametros.Any(p => p is null))
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "CONFIGURACAO_VALORES_INVALIDOS" }));
        return Executar(u => configuracoes.RestaurarAsync(u, grupo, auditoriaId, dados, ct));
    }

    private Task<IActionResult> Consultar(string grupo, CancellationToken ct)
        => Executar(u => configuracoes.ConsultarAsync(u, grupo, ct));

    private Task<IActionResult> Atualizar(string grupo, AtualizarConfiguracaoOperacional dados, CancellationToken ct)
    {
        if (dados.Parametros.Any(p => p is null))
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "CONFIGURACAO_VALORES_INVALIDOS" }));
        return Executar(u => configuracoes.AtualizarAsync(u, grupo, dados, ct));
    }

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoConfiguracao<T>>> acao)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado.Resultado switch
        {
            Sucesso => Ok(resultado.Dados),
            Proibido => Forbid(),
            NaoEncontrado => NotFound(),
            Invalido => BadRequest(new { codigo = "CONFIGURACAO_VALORES_INVALIDOS" }),
            Conflito => Conflict(new { codigo = "CONFIGURACAO_VERSAO_DESATUALIZADA" }),
            _ => throw new InvalidOperationException("Resultado de configuração operacional desconhecido.")
        };
    }
}
