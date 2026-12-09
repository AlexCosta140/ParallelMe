using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Usuarios;
namespace ParallelMe.Infrastructure.Data.Configurations.Usuarios;
public sealed class ProgressoOnboardingConfiguration : IEntityTypeConfiguration<ProgressoOnboarding>
{
    public void Configure(EntityTypeBuilder<ProgressoOnboarding> b)
    {
        b.ToTable("ProgressoOnboarding", "usuarios");
        b.HasKey(x => x.ProgressoOnboardingId);
        b.Property(x => x.ProgressoOnboardingId).ValueGeneratedNever();
        b.Property(x => x.Status).HasColumnType("varchar(20)");
        b.HasIndex(x => new { x.UsuarioId, x.EtapaOnboardingId }).IsUnique();
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<EtapaOnboarding>().WithMany().HasForeignKey(x => x.EtapaOnboardingId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.DataInicio).HasColumnType("datetime2(3)");
        b.Property(x => x.DataConclusao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataIgnorada).HasColumnType("datetime2(3)");
        b.Property(x => x.DataReabertura).HasColumnType("datetime2(3)");
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
    }
}
