using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class VidaConfiguration : IEntityTypeConfiguration<Vida>
{
    public void Configure(EntityTypeBuilder<Vida> b)
    {
        b.ToTable("Vidas", "vidas", t =>
        {
            t.UseSqlOutputClause(false);
            t.HasCheckConstraint("CK_Vidas_Nome", "LEN(LTRIM(RTRIM(Nome))) > 0");
            t.HasCheckConstraint("CK_Vidas_Inativacao", "(StatusVida = 1 AND DataInativacao IS NULL) OR (StatusVida = 2 AND DataInativacao IS NOT NULL) OR StatusVida IN (3,4)");
            t.HasCheckConstraint("CK_Vidas_Status", "StatusVida IN (1,2,3,4)");
            t.HasCheckConstraint("CK_Vidas_ExclusaoDatas", "(StatusVida IN (1,2) AND SolicitacaoExclusaoEm IS NULL AND ExclusaoDefinitivaPrevistaEm IS NULL AND ExclusaoSolicitadaPorUsuarioId IS NULL) OR (StatusVida IN (3,4) AND SolicitacaoExclusaoEm IS NOT NULL AND ExclusaoDefinitivaPrevistaEm IS NOT NULL AND ExclusaoDefinitivaPrevistaEm > SolicitacaoExclusaoEm AND ExclusaoSolicitadaPorUsuarioId IS NOT NULL)");
        });
        b.HasKey(x => x.VidaId).HasName("PK_Vidas");
        b.Property(x => x.VidaId).ValueGeneratedNever();
        b.Property(x => x.VersaoRegistro).IsRowVersion().IsRequired();
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.Property(x => x.Descricao).HasMaxLength(1000);
        b.Property(x => x.ImagemCapaUrl).HasMaxLength(2048);
        b.Property(x => x.Icone).HasMaxLength(100);
        b.Property(x => x.Cor).HasMaxLength(20);
        b.Property(x => x.StatusVida).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataInativacao).HasColumnType("datetime2(3)");
        b.Property(x => x.SolicitacaoExclusaoEm).HasColumnType("datetime2(3)");
        b.Property(x => x.ExclusaoDefinitivaPrevistaEm).HasColumnType("datetime2(3)");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x=>x.ExclusaoSolicitadaPorUsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Vidas_ExclusaoSolicitadaPorUsuario");
        b.HasIndex(x=>new{x.ExclusaoDefinitivaPrevistaEm,x.VidaId}).IncludeProperties(x=>x.ExclusaoSolicitadaPorUsuarioId).HasFilter("StatusVida = 3").HasDatabaseName("IX_Vidas_Exclusao_Prazo");
        b.HasOne<CategoriaVida>().WithMany().HasForeignKey(x => x.CategoriaVidaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Vidas_CategoriasVida");
        b.HasIndex(x => x.CategoriaVidaId).IncludeProperties(x => new { x.Nome, x.StatusVida }).HasDatabaseName("IX_Vidas_CategoriaVida");
    }
}
