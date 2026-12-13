using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.Services.Vidas;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Services.Admin;
using Microsoft.Extensions.DependencyInjection;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.Services.Privacidade;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Application.Services.Seguranca;

namespace ParallelMe.Application.DependencyInjection;

public static class ApplicationDependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        services.AddScoped<CadastroUsuarioService>();
        services.AddScoped<ICadastroUsuarioService>(sp => sp.GetRequiredService<CadastroUsuarioService>());

        services.AddScoped<
            IPoliticasPrivacidadeService,
            PoliticasPrivacidadeService>();
        
        services.AddScoped<IAutenticacaoService, AutenticacaoService>();

        services.AddScoped<ConfiguracoesSeguranca>();
        services.AddScoped<IHistoricoSenhaService, HistoricoSenhaService>();
        services.AddScoped<AlteracaoSenhaService>();
        services.AddScoped<IPoliticaSenhaService, PoliticaSenhaService>();

        services.AddScoped<IParametroSistemaService, ParametroSistemaService>();
        services.AddScoped<ValidacaoDadosPessoais>();
        services.AddScoped<IPerfilUsuarioService, PerfilUsuarioService>();
        services.AddScoped<IPreferenciasUsuarioService, PreferenciasUsuarioService>();
        services.AddScoped<IOnboardingUsuarioService, OnboardingUsuarioService>();
        services.AddScoped<ICategoriaVidaService, CategoriaVidaService>();
        services.AddScoped<IVidaService, VidaService>();
        services.AddScoped<IParticipanteVidaService, ParticipanteVidaService>();
        return services;
    }
}
