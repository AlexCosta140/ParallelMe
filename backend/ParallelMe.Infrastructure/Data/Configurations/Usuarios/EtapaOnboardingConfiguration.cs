using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Usuarios;
namespace ParallelMe.Infrastructure.Data.Configurations.Usuarios;
public sealed class EtapaOnboardingConfiguration : IEntityTypeConfiguration<EtapaOnboarding>
{
    public void Configure(EntityTypeBuilder<EtapaOnboarding> b)
    {
        b.ToTable("EtapasOnboarding", "usuarios");
        b.HasKey(x => x.EtapaOnboardingId);
        b.Property(x => x.EtapaOnboardingId).UseIdentityColumn();
        b.Property(x => x.Codigo).HasColumnType("varchar(60)");
        b.Property(x => x.Nome).HasMaxLength(150);
        b.Property(x => x.Descricao).HasMaxLength(1000);
        b.Property(x => x.Versao).HasColumnType("varchar(20)");
        b.HasIndex(x => new { x.Codigo, x.Versao }).IsUnique();
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
    }
}
