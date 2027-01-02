using ParallelMe.Infrastructure.Repositories.IA;
using ParallelMe.Infrastructure.Repositories.Armazenamento;
using Azure.Core;
using Azure.Identity;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Infrastructure.Repositories.Notificacoes;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Infrastructure.Repositories.Suporte;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Infrastructure.Repositories.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Infrastructure.Security;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Infrastructure.Repositories.Privacidade;
using ParallelMe.Infrastructure.Repositories.Seguranca;

namespace ParallelMe.Infrastructure.DependencyInjection;

public static class InfrastructureDependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration
            .GetConnectionString("ParallelMe");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "A conexão 'ParallelMe' não foi configurada.");
        }

        services.AddDbContext<ParallelMeDbContext>(options =>
            options.UseSqlServer(connectionString));
        
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<IFotoPerfil, FotosPerfil>();
        services.AddScoped<ConfirmacaoEmail>();
        services.AddScoped<IAlteracaoEmail, AlteracaoEmail>();
        services.AddScoped<EntregaConfirmacaoEmail>();
        services.AddScoped<ITransporteEmailTransacional, TransporteEmailTransacional>();
        services.AddScoped<IConfirmacaoEmail>(sp => sp.GetRequiredService<ConfirmacaoEmail>());
        
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IHistoricoSenhaRepository, HistoricoSenhaRepository>();
        services.AddScoped<IAlteracaoSenhaRepository, AlteracaoSenhaRepository>();
        
        services.AddScoped<IPoliticaPrivacidadeRepository, PoliticaPrivacidadeRepository>();
        services.AddScoped<IGestaoPoliticas, GestaoPoliticas>();
        services.AddScoped<IAceitesPoliticas, AceitesPoliticas>();
        services.AddScoped<IDireitosTitular, DireitosTitular>();
        services.AddScoped<IEncerramentoConta, EncerramentoConta>();
        services.AddScoped<IDesidentificacaoConta, DesidentificacaoConta>();
        services.AddScoped<IExportacoesDadosPessoais, ExportacoesDadosPessoais>();
        services.AddScoped<IAtendimentoPrivacidade, AtendimentoPrivacidade>();
        
        services.AddScoped<AutenticacaoRepository>();
        services.AddScoped<IAutenticacaoRepository>(sp => sp.GetRequiredService<AutenticacaoRepository>());
        services.AddScoped<IdentidadesExternas>();
        services.AddScoped<TotpConta>();
        services.AddScoped<IGestaoSessoes, GestaoSessoes>();
        services.AddScoped<IRecuperacaoSenha, RecuperacaoSenha>();

        services.AddSingleton(_ => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            MaxResponseContentBufferSize = 1024 * 1024
        });
        services.AddScoped<IVerificadorSenhaComprometida, VerificadorSenhaComprometida>();
        services.AddScoped<IParametroSistemaRepository, ParametroSistemaRepository>();
        services.AddScoped<IParametrosAdministrativos, ParametrosAdministrativos>();
        services.AddScoped<IConfiguracoesOperacionais, ConfiguracoesOperacionais>();
        services.AddScoped<IConsultaAcessoAdministrativo, ConsultaAcessoAdministrativo>();
        services.AddScoped<IGestaoAcessoAdministrativo, GestaoAcessoAdministrativo>();
        services.AddScoped<IPreferenciasUsuarioRepository, PreferenciasUsuarioRepository>();
        services.AddScoped<IOnboardingUsuarioRepository, OnboardingUsuarioRepository>();
        services.AddScoped<ICategoriaVidaRepository, CategoriaVidaRepository>();
        services.AddScoped<ICategoriasPadraoVida, CategoriasPadraoVida>();
        services.AddScoped<IVidaRepository, VidaRepository>();
        services.AddScoped<IHistoriaRepository, HistoriaRepository>();
        services.AddScoped<PesquisaHistoricoVida>();
        services.AddScoped<ComentariosConteudo>();
        services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
        services.AddScoped<IObjetosPrivados, AzureBlobPrivado>();
        services.AddScoped<MigracaoObjetosPrivados>();
        services.AddScoped<IMidiaHistoria, HistoriaRepository>();
        services.AddScoped<IArquivosVida, HistoriaRepository>();
        services.AddScoped<ChatsVida>();
        services.AddScoped<ICapaVida, HistoriaRepository>();
        services.AddScoped<ICategoriasConteudo, CategoriasConteudo>();
        services.AddScoped<ExpurgoAnexosHistoria>();
        services.AddScoped<ExpurgoVidas>();
        services.AddScoped<ExpurgoConteudos>();
        services.AddScoped<IConversasVida, ConversasVida>();
        services.AddScoped<IExportacaoConversa, ConversasVida>();
        services.AddScoped<GestaoCompartilhamentos>();
        services.AddScoped<IPersonalidadesIa, PersonalidadesIa>();
        services.AddScoped<IProvedorConversas, OpenAiConversas>();
        services.AddScoped<IProvedorAvatares, ProvedorAvatares>();
        services.AddScoped<AvataresPrivados>();
        services.AddScoped<IConsultaAdministrativaIa, ConsultaAdministrativaIa>();
        services.AddScoped<GeracaoConversas>();
        services.AddScoped<IGeracaoConversas>(sp => sp.GetRequiredService<GeracaoConversas>());
        services.AddScoped<DecisoesVida>();
        services.AddScoped<IDecisoesVida>(sp => sp.GetRequiredService<DecisoesVida>());
        services.AddScoped<EtapasMissao>();
        services.AddScoped<ColecoesPrivadas>();
        services.AddScoped<LinhaTempoVida>();
        services.AddScoped<LixeiraConteudos>();
        services.AddScoped<LembretesMissoes>();
        services.AddScoped<IMemoriaRepository, MemoriaRepository>();
        services.AddScoped<ISuporteUsuario, SuporteUsuario>();
        services.AddScoped<IAtendimentoSuporte, AtendimentoSuporte>();
        services.AddScoped<TriagemSuporte>();
        services.AddScoped<MetasAtendimento>();
        services.AddScoped<OrganizacaoAtendimento>();
        services.AddScoped<CentralAjuda>();
        services.AddScoped<PrioridadesAtendimento>();
        services.AddScoped<IndicadoresAtendimento>();
        services.AddScoped<IAnexosChamado, AnexosChamado>();
        services.AddScoped<IEditorialSuporte, EditorialSuporte>();
        services.AddScoped<CalculadorCapacidadeVida>();
        services.AddScoped<IParticipanteVidaRepository, ParticipanteVidaRepository>();
        services.AddScoped<IConviteVidaRepository, ConviteVidaRepository>();
        services.AddScoped<ITransferenciaVidaRepository, TransferenciaVidaRepository>();
        services.AddScoped<DispositivosPush>();
        services.AddScoped<ComplexidadeSenha>();
        services.AddScoped<AvisosManutencao>();
        services.AddScoped<IncidentesPublicos>();
        services.AddScoped<ComponentesStatus>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ContinuidadeOperacional>();
        services.AddScoped<RevisoesRetencaoConta>();
        services.AddScoped<INotificacoesUsuario, NotificacoesUsuario>();
        services.AddScoped<PreferenciasCanais>();
        services.AddScoped<IMonitorEmailTransacional, MonitorEmailTransacional>();
        services.AddScoped<AlertasCotaEmail>();
        services.AddScoped<IAlertasCotaEmail>(sp => sp.GetRequiredService<AlertasCotaEmail>());
        services.AddScoped<IConsultasComerciais, ConsultasComerciais>();
        services.AddScoped<IExtratoArmazenamento, ExtratoArmazenamento>();
        services.AddScoped<ICatalogoComercialAdministrativo, CatalogoComercialAdministrativo>();
        services.AddScoped<GatewayPagamento, GatewayPagamentoFake>();
        services.AddScoped<FluxoPagamentos>();
        services.AddScoped<RenovacoesAssinatura>();
        services.AddScoped<AdicionaisContratados>();
        services.AddScoped<SelecaoAdicionaisRenovacao>();
        services.AddScoped<CatalogoLojas>();
        services.AddScoped(sp => new VerificacaoGooglePlay(sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ParallelMeDbContext>(), integracaoExternaPermitida: false));
        services.AddScoped(sp => new VerificacaoAppStore(sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ParallelMeDbContext>(), integracaoExternaPermitida: false));
        services.AddScoped<AssinaturasAppStore>();
        services.AddScoped<DowngradesWeb>();
        services.AddScoped<CotacoesUpgradeWeb>();
        services.AddScoped<ComprasEspacoWeb>();
        services.AddScoped<ComprasVagasWeb>();
        services.AddScoped<ConciliacaoAdicionais>();
        services.AddScoped<AlertasArmazenamento>();
        services.AddScoped<CancelamentoAssinatura>();
        services.AddScoped<ICancelamentoAssinatura>(sp => sp.GetRequiredService<CancelamentoAssinatura>());
        return services;
    }
}
