using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Assinaturas;

namespace ParallelMe.Infrastructure.Data.Configurations.Assinaturas;

public sealed class PlanoConfiguration : IEntityTypeConfiguration<Plano>
{
    public void Configure(EntityTypeBuilder<Plano> b)
    {
        b.ToTable("Planos", "assinaturas", t =>
        {
            t.HasCheckConstraint("CK_Planos_Codigo", "CodigoPlano IN ('A','B','C')");
            t.HasCheckConstraint("CK_Planos_Nome", "LEN(LTRIM(RTRIM(Nome))) > 0");
            t.HasCheckConstraint("CK_Planos_Valor", "ValorMensal IS NULL OR ValorMensal >= 0");
            t.HasCheckConstraint("CK_Planos_Vidas", "QuantidadeVidasIncluidas >= 2");
        });
        b.HasKey(x => x.PlanoId).HasName("PK_Planos");
        b.Property(x => x.PlanoId).ValueGeneratedNever();
        b.Property(x => x.CodigoPlano).HasColumnType("char(1)").IsUnicode(false).IsFixedLength().HasMaxLength(1).IsRequired();
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.Property(x => x.Descricao).HasMaxLength(1000);
        b.Property(x => x.ValorMensal).HasPrecision(12, 2);
        b.Property(x => x.Moeda).HasColumnType("char(3)").IsUnicode(false).IsFixedLength().HasMaxLength(3).IsRequired();
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
        b.HasAlternateKey(x => x.CodigoPlano).HasName("UQ_Planos_Codigo");
    }
}
