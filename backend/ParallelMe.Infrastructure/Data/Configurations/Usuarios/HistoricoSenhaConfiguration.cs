using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Usuarios;

public class HistoricoSenhaConfiguration : IEntityTypeConfiguration<HistoricoSenha>
{
    public void Configure(EntityTypeBuilder<HistoricoSenha> builder)
    {
        builder.ToTable("HistoricoSenhas", "usuarios");

        builder.HasKey(h => h.HistoricoSenhaId);

        builder.Property(h => h.HistoricoSenhaId)
            .HasColumnName("HistoricoSenhaId")
            .HasColumnType("bigint")
            .ValueGeneratedOnAdd();

        builder.Property(h => h.UsuarioId)
            .HasColumnName("UsuarioId")
            .HasColumnType("uniqueidentifier")
            .IsRequired();

        builder.Property(h => h.PasswordHash)
            .HasMaxLength(1024)
            .IsRequired();

        builder.Property(h => h.AlgoritmoHash)
            .HasMaxLength(80)
            .IsRequired();

        builder.Property(h => h.ParametrosHash)
            .HasMaxLength(1000)
            .IsRequired(false);

        builder.Property(h => h.DataRegistro)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(h => h.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_HistoricoSenhas_Usuarios");

        builder.HasIndex(h => new { h.UsuarioId, h.DataRegistro })
            .IsDescending(false, true)
            .HasDatabaseName("IX_HistoricoSenhas_Usuario_Data");
    }
}
