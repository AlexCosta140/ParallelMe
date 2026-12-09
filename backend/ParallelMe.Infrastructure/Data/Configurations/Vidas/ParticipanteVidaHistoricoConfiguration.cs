using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class ParticipanteVidaHistoricoConfiguration : IEntityTypeConfiguration<ParticipanteVidaHistorico>
{
    public void Configure(EntityTypeBuilder<ParticipanteVidaHistorico> b)
    {
        b.ToTable("ParticipantesHistorico", "vidas", t =>
        {
            t.HasCheckConstraint("CK_ParticipantesHistorico_TipoEvento", "TipoEvento IN (1,2,3,4,5,6,7,8,9,10,11,12,13,14)");
            t.HasCheckConstraint("CK_ParticipantesHistorico_PapelAnterior", "PapelAnterior IS NULL OR PapelAnterior IN (1,2,3)");
            t.HasCheckConstraint("CK_ParticipantesHistorico_PapelNovo", "PapelNovo IS NULL OR PapelNovo IN (1,2,3)");
            t.HasCheckConstraint("CK_ParticipantesHistorico_DadosEventoJson", "DadosEvento IS NULL OR ISJSON(DadosEvento) = 1");
            t.HasCheckConstraint("CK_ParticipantesHistorico_IdentificacaoAfetado", "UsuarioAfetadoId IS NOT NULL OR EmailAfetado IS NOT NULL");
        });
        b.HasKey(x => x.ParticipanteHistoricoId).HasName("PK_ParticipantesHistorico");
        b.Property(x => x.ParticipanteHistoricoId).UseIdentityColumn();
        b.Property(x => x.EmailAfetado).HasMaxLength(640);
        b.Property(x => x.TipoEvento).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.PapelAnterior).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.PapelNovo).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.DadosEvento).HasColumnType("nvarchar(max)");
        b.Property(x => x.DataEvento).HasColumnType("datetime2(7)");
        b.Property(x => x.TransferenciaId).HasColumnType("uniqueidentifier").IsRequired(false);
        b.HasOne<Vida>().WithMany().HasForeignKey(x => x.VidaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_ParticipantesHistorico_Vidas");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioAfetadoId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_ParticipantesHistorico_UsuarioAfetado");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioResponsavelId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_ParticipantesHistorico_UsuarioResponsavel");
        b.HasOne<ConviteVida>().WithMany().HasForeignKey(x => x.ConviteId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_ParticipantesHistorico_Convites");
        b.HasOne<TransferenciaPropriedadeVida>().WithMany().HasForeignKey(x => x.TransferenciaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_ParticipantesHistorico_Transferencia");
        b.HasIndex(x => new { x.VidaId, x.DataEvento }).IsDescending(false, true).IncludeProperties(x => new { x.TipoEvento, x.UsuarioAfetadoId, x.UsuarioResponsavelId, x.PapelAnterior, x.PapelNovo }).HasDatabaseName("IX_ParticipantesHistorico_Vida_Data");
        b.HasIndex(x => new { x.UsuarioAfetadoId, x.DataEvento }).IsDescending(false, true).HasFilter("UsuarioAfetadoId IS NOT NULL").HasDatabaseName("IX_ParticipantesHistorico_UsuarioAfetado_Data");
        b.HasIndex(x => x.ConviteId).HasFilter("ConviteId IS NOT NULL").HasDatabaseName("IX_ParticipantesHistorico_Convite");
    }
}
