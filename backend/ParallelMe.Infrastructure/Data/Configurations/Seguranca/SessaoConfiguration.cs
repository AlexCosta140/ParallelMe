using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Seguranca;

namespace ParallelMe.Infrastructure.Data.Configurations.Seguranca;

public class SessaoConfiguration : IEntityTypeConfiguration<Sessao>
{
    public void Configure(EntityTypeBuilder<Sessao> builder)
    {
        builder.ToTable("Sessoes", "seguranca", tabela => tabela.UseSqlOutputClause(false));

        builder.HasKey(x => x.SessaoId)
            .HasName("PK_SegSessoes");

        builder.Property(x => x.SessaoId)
            .HasColumnType("uniqueidentifier")
            .ValueGeneratedNever();

        builder.Property(x => x.UsuarioId)
            .HasColumnType("uniqueidentifier")
            .IsRequired();

        builder.Property(x => x.DispositivoId)
            .HasColumnType("uniqueidentifier");

        builder.Property(x => x.StatusSessao)
            .HasColumnType("varchar(20)")
            .HasMaxLength(20)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.EnderecoIP)
            .HasColumnType("varchar(45)")
            .HasMaxLength(45)
            .IsUnicode(false);

        builder.Property(x => x.UserAgent)
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000);

        builder.Property(x => x.DataCriacao)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(x => x.UltimaAtividade)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(x => x.DataExpiracao)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(x => x.DataEncerramento)
            .HasColumnType("datetime2(3)");

        builder.Property(x => x.MotivoEncerramento)
            .HasColumnType("varchar(40)")
            .HasMaxLength(40)
            .IsUnicode(false);
    }
}