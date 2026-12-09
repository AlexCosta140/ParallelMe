using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Admin;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Domain.Entities.Seguranca;

namespace ParallelMe.Infrastructure.Data;

public class ParallelMeDbContext : DbContext
{
    public ParallelMeDbContext(
        DbContextOptions<ParallelMeDbContext> options)
        : base(options)
    {
    }

    // Entidades
    public DbSet<Usuario> Usuarios => Set<Usuario>();

    public DbSet<Credencial> Credenciais => Set<Credencial>();

    public DbSet<HistoricoSenha> HistoricoSenhas =>
        Set<HistoricoSenha>();

    public DbSet<PoliticaPrivacidade> PoliticasPrivacidade =>
        Set<PoliticaPrivacidade>();

    public DbSet<AceitePolitica> AceitesPoliticas =>
        Set<AceitePolitica>();

    public DbSet<Sessao> Sessoes => Set<Sessao>();

    public DbSet<TokenAtualizacao> TokensAtualizacao =>
        Set<TokenAtualizacao>();

    public DbSet<ParametroSistema> ParametrosSistema => Set<ParametroSistema>();

    public DbSet<PreferenciaConta> PreferenciasConta => Set<PreferenciaConta>();

    public DbSet<EtapaOnboarding> EtapasOnboarding => Set<EtapaOnboarding>();
    public DbSet<ProgressoOnboarding> ProgressoOnboarding => Set<ProgressoOnboarding>();

    public DbSet<CategoriaVida> CategoriasVida => Set<CategoriaVida>();

    public DbSet<ConviteVida> ConvitesVida => Set<ConviteVida>();
    public DbSet<Vida> Vidas => Set<Vida>();
    public DbSet<ParticipanteVida> ParticipantesVida => Set<ParticipanteVida>();
    public DbSet<ParticipanteVidaHistorico> ParticipantesVidaHistorico => Set<ParticipanteVidaHistorico>();
    public DbSet<TransferenciaPropriedadeVida> TransferenciasPropriedade => Set<TransferenciaPropriedadeVida>();
    public DbSet<Plano> Planos => Set<Plano>();
    public DbSet<Assinatura> Assinaturas => Set<Assinatura>();
    public DbSet<AssinaturaVidaAdicional> AssinaturasVidasAdicionais => Set<AssinaturaVidaAdicional>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ParallelMeDbContext).Assembly);
    }
}
