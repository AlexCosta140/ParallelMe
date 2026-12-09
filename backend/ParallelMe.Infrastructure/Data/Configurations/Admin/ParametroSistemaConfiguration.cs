using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Admin;

namespace ParallelMe.Infrastructure.Data.Configurations.Admin;

public sealed class ParametroSistemaConfiguration : IEntityTypeConfiguration<ParametroSistema>
{
    public void Configure(EntityTypeBuilder<ParametroSistema> builder)
    {
        builder.ToTable("ParametrosSistema", "admin", t => t.HasCheckConstraint(
            "CK_ParametrosSistema_Tipo", "[TipoValor] IN ('DATA','JSON','BOOLEANO','DECIMAL','INTEIRO','TEXTO')"));
        builder.HasKey(p => p.ParametroSistemaId).HasName("PK_ParametrosSistema");
        builder.Property(p => p.ParametroSistemaId).HasDefaultValueSql("NEWSEQUENTIALID()").ValueGeneratedOnAdd();
        builder.Property(p => p.Chave).HasMaxLength(150).IsUnicode(false).IsRequired();
        builder.HasIndex(p => p.Chave).IsUnique().HasDatabaseName("UQ_ParametrosSistema_Chave");
        builder.Property(p => p.Nome).HasMaxLength(150).IsRequired();
        builder.Property(p => p.Descricao).HasMaxLength(500);
        builder.Property(p => p.Valor).HasColumnType("nvarchar(max)");
        builder.Property(p => p.TipoValor).HasMaxLength(30).IsUnicode(false).HasDefaultValue("TEXTO").IsRequired();
        builder.Property(p => p.Grupo).HasMaxLength(80).IsUnicode(false).HasDefaultValue("GERAL").IsRequired();
        builder.Property(p => p.Editavel).HasDefaultValue(true);
        builder.Property(p => p.Ativo).HasDefaultValue(true);
        builder.Property(p => p.DataCriacao).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(p => p.DataAlteracao).HasColumnType("datetime2(3)");
        builder.Property(p => p.AlteradoPorUsuarioId).HasColumnType("uniqueidentifier");
    }
}
