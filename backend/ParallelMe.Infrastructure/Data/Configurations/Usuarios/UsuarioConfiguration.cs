
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Usuarios;

public class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("Usuarios", "usuarios");

        builder.HasKey(u => u.UsuarioId);

        builder.Property(u => u.UsuarioId)
            .HasColumnName("UsuarioId")
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWSEQUENTIALID()")
            .ValueGeneratedOnAdd();

        builder.Property(u => u.Nome)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(u => u.Sobrenome)
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(u => u.Email)
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(u => u.EmailNormalizado)
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(u => u.DataNascimento)
            .HasColumnType("date")
            .IsRequired();

        builder.Property(u => u.FotoPerfilUrl)
            .HasMaxLength(2048)
            .IsRequired(false);

        builder.Property(u => u.EmailConfirmado)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(u => u.DataConfirmacaoEmail)
            .HasColumnType("datetime2(3)")
            .IsRequired(false);

        builder.Property(u => u.StatusConta)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .HasDefaultValue(StatusContaEnum.PendenteConfirmacao)
            .IsRequired();

        builder.Property(u => u.FalhasLoginConsecutivas)
            .HasDefaultValue((short)0)
            .IsRequired();

        builder.Property(u => u.BloqueadoAte)
            .HasColumnType("datetime2(3)")
            .IsRequired(false);

        builder.Property(u => u.DataAceiteTermos)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(u => u.VersaoTermosAceita)
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(u => u.DataAceitePrivacidade)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(u => u.VersaoPrivacidadeAceita)
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(u => u.DataCriacao)
            .HasColumnType("datetime2(3)")
            .HasDefaultValueSql("SYSUTCDATETIME()")
            .ValueGeneratedOnAdd();

        builder.Property(u => u.DataAlteracao)
            .HasColumnType("datetime2(3)")
            .IsRequired(false);

        builder.Property(u => u.DataUltimoAcesso)
            .HasColumnType("datetime2(3)")
            .IsRequired(false);

        builder.HasIndex(u => u.EmailNormalizado)
            .IsUnique()
            .HasDatabaseName("UQ_Usuarios_EmailNormalizado");
    }
}
