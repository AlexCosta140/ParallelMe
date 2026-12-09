using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Assinaturas;

public sealed class AssinaturaVidaAdicionalConfiguration : IEntityTypeConfiguration<AssinaturaVidaAdicional>
{
    public void Configure(EntityTypeBuilder<AssinaturaVidaAdicional> b)
    {
        b.ToTable("AssinaturasVidasAdicionais", "assinaturas");
        b.HasKey(x => x.AssinaturaVidaAdicionalId).HasName("PK_AssinaturasVidasAdicionais");
        b.Property(x => x.AssinaturaVidaAdicionalId).ValueGeneratedNever();
        b.Property(x => x.StatusAdicional).HasColumnType("varchar(30)").IsUnicode(false).HasMaxLength(30).IsRequired();
        b.Property(x => x.ValorMensal).HasPrecision(12, 2);
        b.Property(x => x.Moeda).HasColumnType("char(3)").IsUnicode(false).IsFixedLength().HasMaxLength(3).IsRequired();
        b.Property(x => x.DataInicioVigencia).HasColumnType("datetime2(3)");
        b.Property(x => x.DataFimVigencia).HasColumnType("datetime2(3)");
        b.Property(x => x.DataSolicitacaoCancelamento).HasColumnType("datetime2(3)");
        b.Property(x => x.DataCancelamentoEfetivo).HasColumnType("datetime2(3)");
        b.Property(x => x.ReferenciaPagamento).HasMaxLength(200);
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
        b.HasOne<Assinatura>().WithMany().HasForeignKey(x => x.AssinaturaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_AssinaturasVidasAdicionais_Assinatura");
    }
}
