using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Privacidade;

public class AceitePoliticaConfiguration
    : IEntityTypeConfiguration<AceitePolitica>
{
    public void Configure(EntityTypeBuilder<AceitePolitica> builder)
    {
        builder.ToTable("AceitesPoliticas", "privacidade");

        builder.HasKey(a => a.AceitePoliticaId);

        builder.Property(a => a.AceitePoliticaId)
            .HasColumnType("uniqueidentifier")
            .ValueGeneratedNever();

        builder.Property(a => a.UsuarioId)
            .HasColumnType("uniqueidentifier")
            .IsRequired();

        builder.Property(a => a.PoliticaPrivacidadeId)
            .HasColumnType("uniqueidentifier")
            .IsRequired();

        builder.Property(a => a.Aceito)
            .IsRequired();

        builder.Property(a => a.DataResposta)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.Property(a => a.Origem)
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(a => a.VersaoAplicativo)
            .HasColumnType("varchar(40)")
            .HasMaxLength(40);

        builder.Property(a => a.TextoApresentadoHash)
            .HasColumnType("varbinary(32)");

        builder.Property(a => a.EnderecoIPHash)
            .HasColumnType("varbinary(32)");

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(a => a.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PoliticaPrivacidade>()
            .WithMany()
            .HasForeignKey(a => a.PoliticaPrivacidadeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}