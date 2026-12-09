using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Data.Configurations.Vidas;

public sealed class ConviteVidaConfiguration : IEntityTypeConfiguration<ConviteVida>
{
    public void Configure(EntityTypeBuilder<ConviteVida> b)
    {
        b.ToTable("Convites", "vidas", t =>
        {
            t.HasCheckConstraint("CK_Convites_Papel", "PapelConvidado IN (2,3)");
            t.HasCheckConstraint("CK_Convites_Status", "StatusConvite IN (1,2,3,4,5)");
            t.HasCheckConstraint("CK_Convites_Datas", "DataExpiracao > DataCriacao");
        });
        b.HasKey(x => x.ConviteId).HasName("PK_Convites");
        b.Property(x => x.ConviteId).ValueGeneratedNever();
        b.Property(x => x.EmailDestino).HasMaxLength(320).IsRequired();
        b.Property(x => x.EmailDestinoNormalizado).HasMaxLength(320).IsRequired();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("UQ_Convites_TokenHash");
        b.Property(x => x.PapelConvidado).HasConversion<byte>();
        b.Property(x => x.StatusConvite).HasConversion<byte>();
        b.Property(x => x.DataCriacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataExpiracao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataResposta).HasColumnType("datetime2(3)");
        b.Property(x => x.DataRevogacao).HasColumnType("datetime2(3)");
        b.Property(x => x.DataUltimoEnvio).HasColumnType("datetime2(3)").IsRequired();
        b.HasOne<Vida>().WithMany().HasForeignKey(x => x.VidaId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Convites_Vidas");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioConvidadoId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Convites_UsuarioConvidado");
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ConvidadoPorUsuarioId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_Convites_ConvidadoPor");
        b.HasIndex(x => new { x.VidaId, x.StatusConvite, x.DataExpiracao }).IncludeProperties(x => new { x.EmailDestinoNormalizado, x.PapelConvidado, x.DataCriacao }).HasDatabaseName("IX_Convites_Vida_Status_Expiracao");
        b.HasIndex(x => new { x.EmailDestinoNormalizado, x.StatusConvite, x.DataExpiracao }).HasDatabaseName("IX_Convites_Email_Status");
        b.HasIndex(x => x.UsuarioConvidadoId).HasFilter("UsuarioConvidadoId IS NOT NULL").HasDatabaseName("IX_Convites_UsuarioConvidado");
        b.HasIndex(x => new { x.VidaId, x.EmailDestinoNormalizado, x.DataUltimoEnvio }).IsDescending(false, false, true).HasDatabaseName("IX_Convites_Vida_Email_UltimoEnvio");
        b.HasIndex(x => new { x.VidaId, x.EmailDestinoNormalizado }).IsUnique().HasFilter("[StatusConvite] = 1").HasDatabaseName("UX_Convites_Vida_Email_Pendente");
    }
}
