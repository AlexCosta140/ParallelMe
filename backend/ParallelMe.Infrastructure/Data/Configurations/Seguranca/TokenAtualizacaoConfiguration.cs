using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Seguranca;

namespace ParallelMe.Infrastructure.Data.Configurations.Seguranca;

public class TokenAtualizacaoConfiguration
    : IEntityTypeConfiguration<TokenAtualizacao>
{
    public void Configure(EntityTypeBuilder<TokenAtualizacao> builder)
    {
        builder.ToTable("TokensAtualizacao", "seguranca");

        builder.HasKey(x => x.TokenAtualizacaoId)
            .HasName("PK_SegTokens");

        builder.Property(x => x.TokenAtualizacaoId)
            .HasColumnType("bigint")
            .ValueGeneratedOnAdd();

        builder.Property(x => x.SessaoId)
            .HasColumnType("uniqueidentifier")
            .IsRequired();

        builder.Property(x => x.HashToken)
            .HasColumnType("varbinary(32)")
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.TokenAnteriorId)
            .HasColumnType("bigint");

        builder.Property(x => x.DataCriacao)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(x => x.DataExpiracao)
            .HasColumnType("datetime2(3)")
            .IsRequired();

        builder.Property(x => x.DataUtilizacao)
            .HasColumnType("datetime2(3)");

        builder.Property(x => x.DataRevogacao)
            .HasColumnType("datetime2(3)");

        builder.Property(x => x.MotivoRevogacao)
            .HasColumnType("varchar(40)")
            .HasMaxLength(40)
            .IsUnicode(false);

        builder.HasOne<Sessao>()
            .WithMany()
            .HasForeignKey(x => x.SessaoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TokenAtualizacao>()
            .WithMany()
            .HasForeignKey(x => x.TokenAnteriorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}