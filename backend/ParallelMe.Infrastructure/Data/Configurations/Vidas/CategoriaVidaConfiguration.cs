using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;
namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;
public sealed class CategoriaVidaConfiguration : IEntityTypeConfiguration<CategoriaVida>
{
 public void Configure(EntityTypeBuilder<CategoriaVida> b)
 {
  b.ToTable("CategoriasVida", "vidas");
  b.HasKey(x => x.CategoriaVidaId);
  b.Property(x => x.CategoriaVidaId).ValueGeneratedNever();
  b.Property(x => x.Nome).HasMaxLength(80).UseCollation("Latin1_General_100_CI_AI").IsRequired();
  b.Property(x => x.Descricao).HasMaxLength(500);
  b.Property(x => x.Icone).HasMaxLength(100);
  b.Property(x => x.Cor).HasMaxLength(20);
  b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
  b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
  b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.NoAction);
  b.HasIndex(x => x.Nome).IsUnique().HasFilter("[UsuarioId] IS NULL").HasDatabaseName("UX_CategoriasVida_Sistema_Nome");
  b.HasIndex(x => new { x.UsuarioId, x.Nome }).IsUnique().HasFilter("[UsuarioId] IS NOT NULL").HasDatabaseName("UX_CategoriasVida_Usuario_Nome");
 }
}
