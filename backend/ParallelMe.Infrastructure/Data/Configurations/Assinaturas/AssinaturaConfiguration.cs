using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Assinaturas;

public sealed class AssinaturaConfiguration : IEntityTypeConfiguration<Assinatura>
{
    public void Configure(EntityTypeBuilder<Assinatura> b)
    {
        b.ToTable("Assinaturas", "assinaturas");
        b.HasKey(x => x.AssinaturaId).HasName("PK_Assinaturas");
        b.Property(x => x.AssinaturaId).ValueGeneratedNever();
        b.Property(x => x.StatusAssinatura).HasColumnType("varchar(20)").IsUnicode(false).HasMaxLength(20).IsRequired();
        b.Property(x => x.ProvedorPagamento).HasMaxLength(80);
        b.Property(x => x.ClientePagamentoRef).HasMaxLength(200);
        b.Property(x => x.AssinaturaPagamentoRef).HasMaxLength(200);
        b.Property(x => x.DataContratacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataInicioVigencia).HasColumnType("datetime2(3)");
        b.Property(x => x.DataFimPeriodoAtual).HasColumnType("datetime2(3)");
        b.Property(x => x.DataSolicitacaoCancelamento).HasColumnType("datetime2(3)");
        b.Property(x => x.DataCancelamentoEfetivo).HasColumnType("datetime2(3)");
        b.Property(x => x.DataSuspensao).HasColumnType("datetime2(3)");
        b.Property(x => x.MotivoSuspensao).HasMaxLength(500);
        b.Property(x => x.DataReativacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataFimToleranciaPagamento).HasColumnType("datetime2(3)");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Assinaturas_Usuario");
        b.HasOne<Plano>().WithMany().HasForeignKey(x => x.PlanoId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Assinaturas_Plano");
    }
}
