
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Privacidade;

namespace ParallelMe.Infrastructure.Data.Configurations.Privacidade;

public class PoliticaPrivacidadeConfiguration
    : IEntityTypeConfiguration<PoliticaPrivacidade>
{
    public void Configure(EntityTypeBuilder<PoliticaPrivacidade> builder)
    {
        builder.ToTable("PoliticasPrivacidade", "privacidade");

        builder.HasKey(p => p.PoliticaPrivacidadeId);

        builder.Property(p => p.PoliticaPrivacidadeId)
            .HasColumnType("uniqueidentifier")
            .ValueGeneratedNever();

        builder.Property(p => p.TipoPolitica)
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(p => p.Codigo)
            .HasColumnType("varchar(80)")
            .HasMaxLength(80)
            .IsRequired();

        builder.Property(p => p.Versao)
            .HasColumnType("nvarchar(40)")
            .HasMaxLength(40)
            .IsRequired();

        builder.Property(p => p.Titulo)
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(p => p.Conteudo)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(p => p.ConteudoHash)
            .HasColumnType("varbinary(32)");

        builder.Property(p => p.URLPublica)
            .HasColumnType("nvarchar(2048)")
            .HasMaxLength(2048);

        builder.Property(p => p.Obrigatoria)
            .IsRequired();

        builder.Property(p => p.DataPublicacao)
            .HasColumnType("datetime2");

        builder.Property(p => p.DataInicioVigencia)
            .HasColumnType("datetime2");

        builder.Property(p => p.DataFimVigencia)
            .HasColumnType("datetime2");

        builder.Property(p => p.Ativa)
            .IsRequired();

        builder.Property(p => p.CriadoPorUsuarioId)
            .HasColumnType("uniqueidentifier");

        builder.Property(p => p.DataCriacao)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.HasOne<ParallelMe.Domain.Entities.Usuarios.Usuario>()
            .WithMany()
            .HasForeignKey(p => p.CriadoPorUsuarioId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
