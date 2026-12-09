using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Usuarios;

public class CredencialConfiguration : IEntityTypeConfiguration<Credencial>
{
    public void Configure(EntityTypeBuilder<Credencial> builder)
    {
        builder.ToTable("Credenciais", "usuarios");

        builder.HasKey(c => c.UsuarioId);

        builder.Property(c => c.UsuarioId)
            .HasColumnName("UsuarioId")
            .HasColumnType("uniqueidentifier")
            .ValueGeneratedNever();

        builder.Property(c => c.PasswordHash)
            .HasMaxLength(1024)
            .IsRequired();

        builder.Property(c => c.AlgoritmoHash)
            .HasMaxLength(80)
            .IsRequired();

        builder.Property(c => c.ParametrosHash)
            .HasMaxLength(1000)
            .IsRequired(false);

        builder.Property(c => c.DataCriacao)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(c => c.DataAlteracao)
            .HasColumnType("datetime2(3)")
            .IsRequired(false);

        builder.Property(c => c.DataUltimaAlteracaoSenha)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(c => c.ExigirTrocaSenha)
            .IsRequired();

        // Relacionamento: uma credencial pertence a um usuário.
        builder.HasOne<Usuario>()
            .WithOne(u => u.Credencial)
            .HasForeignKey<Credencial>(c => c.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
