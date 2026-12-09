using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class TransferenciaPropriedadeVidaConfiguration : IEntityTypeConfiguration<TransferenciaPropriedadeVida>
{
    public void Configure(EntityTypeBuilder<TransferenciaPropriedadeVida> b)
    {
        b.ToTable("TransferenciasPropriedade", "vidas", t =>
        {
            t.HasCheckConstraint("CK_TransferenciasPropriedade_Usuarios", "ProprietarioAtualUsuarioId <> DestinatarioUsuarioId");
            t.HasCheckConstraint("CK_TransferenciasPropriedade_Destino", "DestinoProprietarioAtual IN (1,2,3)");
            t.HasCheckConstraint("CK_TransferenciasPropriedade_Status", "StatusTransferencia IN (1,2,3,4,5,6)");
            t.HasCheckConstraint("CK_TransferenciasPropriedade_Datas", "DataExpiracao > DataCriacao AND (DataResposta IS NULL OR (DataResposta >= DataCriacao AND DataResposta < DataExpiracao)) AND (DataCancelamento IS NULL OR DataCancelamento >= DataCriacao)");
            t.HasCheckConstraint("CK_TransferenciasPropriedade_Motivo", "MotivoCancelamento IS NULL OR MotivoCancelamento IN (1,2,3,4,5)");
            t.HasCheckConstraint("CK_TransferenciasPropriedade_Consistencia", """
                (StatusTransferencia IN (1,4) AND DataResposta IS NULL AND DataCancelamento IS NULL AND MotivoCancelamento IS NULL) OR
                (StatusTransferencia IN (2,3) AND DataResposta IS NOT NULL AND DataCancelamento IS NULL AND MotivoCancelamento IS NULL) OR
                (StatusTransferencia = 5 AND DataResposta IS NULL AND DataCancelamento IS NOT NULL AND MotivoCancelamento IS NOT NULL AND MotivoCancelamento = 1) OR
                (StatusTransferencia = 6 AND DataResposta IS NULL AND DataCancelamento IS NOT NULL AND MotivoCancelamento IS NOT NULL AND MotivoCancelamento IN (2,3,4,5))
                """);
        });
        b.HasKey(x => x.TransferenciaId).HasName("PK_TransferenciasPropriedade");
        b.Property(x => x.TransferenciaId).HasDefaultValueSql("NEWSEQUENTIALID()").ValueGeneratedOnAdd();
        b.Property(x => x.DestinoProprietarioAtual).HasConversion<byte>().HasColumnType("tinyint");
        b.Property(x => x.StatusTransferencia).HasConversion<byte>().HasColumnType("tinyint").HasDefaultValue(StatusTransferenciaVidaEnum.Pendente);
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
        b.Property(x => x.DataExpiracao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataResposta).HasColumnType("datetime2(3)");
        b.Property(x => x.DataCancelamento).HasColumnType("datetime2(3)");
        b.Property(x => x.MotivoCancelamento).HasConversion<byte>().HasColumnType("tinyint");
        b.HasOne<Vida>().WithMany().HasForeignKey(x => x.VidaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_TransferenciasPropriedade_Vida");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ProprietarioAtualUsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_TransferenciasPropriedade_Proprietario");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.DestinatarioUsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_TransferenciasPropriedade_Destinatario");
        b.HasIndex(x => x.VidaId).IsUnique().HasFilter("[StatusTransferencia] = 1").HasDatabaseName("UX_TransferenciasPropriedade_Vida_Pendente");
        b.HasIndex(x => new { x.DestinatarioUsuarioId, x.StatusTransferencia, x.DataExpiracao }).HasDatabaseName("IX_TransferenciasPropriedade_Destinatario_Status");
        b.HasIndex(x => new { x.VidaId, x.DataCriacao }).IsDescending(false, true).HasDatabaseName("IX_TransferenciasPropriedade_Vida_DataCriacao");
    }
}
