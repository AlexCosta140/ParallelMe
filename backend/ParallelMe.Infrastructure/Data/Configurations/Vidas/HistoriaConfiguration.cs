using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class HistoriaConfiguration : IEntityTypeConfiguration<Historia>
{
    public void Configure(EntityTypeBuilder<Historia> builder)
    {
        builder.ToTable("Historias", "vidas");
        builder.HasKey(x => x.HistoriaId);
        builder.Property(x => x.HistoriaId).ValueGeneratedNever();
        builder.Property(x => x.VersaoRegistro).IsRowVersion();
        builder.Property(x => x.Titulo).HasMaxLength(200);
        builder.Property(x => x.DataCriacao).HasPrecision(3);
        builder.Property(x => x.DataAlteracao).HasPrecision(3);
    }
}
