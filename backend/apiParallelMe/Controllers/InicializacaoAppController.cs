using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Privacidade;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Infrastructure.Repositories.Seguranca;

namespace apiParallelMe.Controllers;

[ApiController]
[Route("api/app")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InicializacaoAppController : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting("LeituraInicializacaoPublica")]
    [HttpGet("cadastro")]
    public async Task<ActionResult<ConfiguracaoCadastro>> Cadastro(
        [FromServices] ValidacaoDadosPessoais dados,
        [FromServices] ConfiguracoesSeguranca seguranca,
        [FromServices] IPoliticasPrivacidadeService politicas,
        [FromServices] IdentidadesExternas identidades,
        CancellationToken ct)
    {
        var idadeMinima = await dados.ObterIdadeMinimaAsync(ct);
        var senha = await seguranca.ObterSenhaAsync(ct);
        var documentos = await politicas.ObterObrigatoriasVigentesAsync(ct);
        return new ConfiguracaoCadastro(idadeMinima,
            new(senha.Minimo, senha.Maximo, senha.Maiuscula, senha.Minuscula, senha.Numero, senha.Especial),
            documentos,
            new(identidades.Disponivel(ProvedorExterno.Google), identidades.Disponivel(ProvedorExterno.Apple)));
    }

    [HttpGet("conta")]
    public async Task<ActionResult<ResumoContaApp>> Conta(
        [FromServices] IPerfilUsuarioService perfis,
        [FromServices] IPreferenciasUsuarioService preferencias,
        [FromServices] IOnboardingUsuarioService onboarding,
        [FromServices] IAceitesPoliticas aceites,
        [FromServices] INotificacoesUsuario notificacoes,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        var perfil = await perfis.ObterAsync(usuario, ct);
        if (perfil is null)
            return NotFound();

        var preferenciasUsuario = await preferencias.ObterAsync(usuario, ct);
        var progresso = await onboarding.ObterAsync(usuario, ct);
        var pendentes = await aceites.PendentesAsync(usuario, 1, ct);
        var naoLidas = await notificacoes.ContarNaoLidasAsync(usuario, ct);
        return new ResumoContaApp(perfil, preferenciasUsuario, progresso, pendentes.Count != 0, naoLidas);
    }

    public sealed record RegrasSenhaCadastro(int Minimo, int Maximo, bool ExigeMaiuscula, bool ExigeMinuscula,
        bool ExigeNumero, bool ExigeEspecial);
    public sealed record ProvedoresLogin(bool Google, bool Apple);
    public sealed record ConfiguracaoCadastro(int IdadeMinima, RegrasSenhaCadastro Senha,
        IReadOnlyList<PoliticaObrigatoriaResponse> PoliticasObrigatorias, ProvedoresLogin Provedores);
    public sealed record ResumoContaApp(PerfilUsuarioResponse Perfil, PreferenciasUsuarioResponse? Preferencias,
        OnboardingUsuarioResponse? Onboarding, bool TemPoliticasPendentes, int NotificacoesNaoLidas);
}
