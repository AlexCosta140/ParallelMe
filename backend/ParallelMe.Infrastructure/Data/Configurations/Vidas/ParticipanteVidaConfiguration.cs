using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class ParticipanteVidaConfiguration : IEntityTypeConfiguration<ParticipanteVida>
{
    public void Configure(EntityTypeBuilder<ParticipanteVida> b)
    {
        b.ToTable("Participantes", "vidas", t =>
        {
            t.HasCheckConstraint("CK_Participantes_Papel", "Papel IN (1,2,3)");
            t.HasCheckConstraint("CK_Participantes_Status", "StatusParticipacao IN (1,2,3)");
        });
        b.HasKey(x => x.ParticipanteId).HasName("PK_Participantes");
        b.Property(x => x.ParticipanteId).ValueGeneratedNever();
        b.Property(x => x.Papel).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.StatusParticipacao).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.DataEntrada).HasColumnType("datetime2(3)");
        b.Property(x => x.DataAlteracao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataSaida).HasColumnType("datetime2(3)");
        b.HasOne<Vida>().WithMany().HasForeignKey(x => x.VidaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Participantes_Vidas");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Participantes_Usuarios");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AdicionadoPorUsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Participantes_AdicionadoPor");
        b.HasAlternateKey(x => new { x.VidaId, x.UsuarioId }).HasName("UQ_Participantes_Vida_Usuario");
        b.HasIndex(x => x.VidaId).IsUnique().HasFilter("Papel = 1 AND StatusParticipacao = 1").HasDatabaseName("UX_Participantes_Proprietario_Ativo");
        b.HasIndex(x => new { x.UsuarioId, x.StatusParticipacao }).IncludeProperties(x => new { x.VidaId, x.Papel, x.DataEntrada }).HasDatabaseName("IX_Participantes_Usuario_Status");
        b.HasIndex(x => new { x.VidaId, x.StatusParticipacao, x.Papel }).IncludeProperties(x => new { x.UsuarioId, x.DataEntrada }).HasDatabaseName("IX_Participantes_Vida_Status_Papel");
    }
}
