using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Usuarios;
namespace ParallelMe.Infrastructure.Data.Configurations.Usuarios;
public sealed class PreferenciaContaConfiguration : IEntityTypeConfiguration<PreferenciaConta>
{
    public void Configure(EntityTypeBuilder<PreferenciaConta> b)
    {
        b.ToTable("PreferenciasConta", "usuarios");
        b.HasKey(p => p.UsuarioId);
        b.Property(p => p.UsuarioId).ValueGeneratedNever();
        b.HasOne<Usuario>().WithOne().HasForeignKey<PreferenciaConta>(p => p.UsuarioId).OnDelete(DeleteBehavior.NoAction);
        b.Property(p => p.TemaAplicativo).HasColumnType("varchar(10)").IsRequired();
        b.Property(p => p.Idioma).HasColumnType("varchar(10)").IsRequired();
        b.Property(p => p.FusoHorarioId).HasMaxLength(100);
        b.Property(p => p.FormatoData).HasColumnType("varchar(20)").IsRequired();
        b.Property(p => p.EscalaTexto).HasPrecision(4, 2);
        b.Property(p => p.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(p => p.DataAlteracao).HasColumnType("datetime2(3)");
    }
}
