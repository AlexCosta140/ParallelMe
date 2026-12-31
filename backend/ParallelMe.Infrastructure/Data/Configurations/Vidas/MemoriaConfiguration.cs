using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class MemoriaConfiguration : IEntityTypeConfiguration<Memoria>
{
    public void Configure(EntityTypeBuilder<Memoria> builder)
    {
        builder.ToTable("Memorias", "memorias");
        builder.HasKey(x => x.MemoriaId);
        builder.Property(x => x.MemoriaId).ValueGeneratedNever();
        builder.Property(x => x.VersaoRegistro).IsRowVersion();
        builder.Property(x => x.Titulo).HasMaxLength(200);
        builder.Property(x => x.DataCriacao).HasPrecision(3);
        builder.Property(x => x.DataAlteracao).HasPrecision(3);
    }
}
