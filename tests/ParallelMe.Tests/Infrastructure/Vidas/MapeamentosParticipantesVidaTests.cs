using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using Xunit;

namespace ParallelMe.Tests.Infrastructure.Vidas;

public sealed class MapeamentosParticipantesVidaTests
{
    private static ParallelMeDbContext CriarContexto() => new(
        new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer("Server=localhost;Database=ParallelMe_Test;Integrated Security=True;TrustServerCertificate=True")
            .Options);

    private static IEntityType Entidade<T>(ParallelMeDbContext db) =>
        db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(T))
        ?? throw new InvalidOperationException(typeof(T).Name);

    private static string Normalizar(string? sql) => string.Concat((sql ?? "").Where(c => !char.IsWhiteSpace(c) && c != '[' && c != ']')).ToUpperInvariant();

    [Theory]
    [InlineData(typeof(ConviteVida), "Convites")]
    [InlineData(typeof(ParticipanteVidaHistorico), "ParticipantesHistorico")]
    [InlineData(typeof(TransferenciaPropriedadeVida), "TransferenciasPropriedade")]
    public void TabelasRegistradas(Type tipo, string tabela)
    {
        using var db = CriarContexto();
        var e = db.GetService<IDesignTimeModel>().Model.FindEntityType(tipo)!;
        Assert.NotNull(e);
        Assert.Equal("vidas", e.GetSchema());
        Assert.Equal(tabela, e.GetTableName());
    }

    [Theory]
    [InlineData(typeof(ConviteVida), "DataUltimoEnvio", "datetime2(3)", false)]
    [InlineData(typeof(ParticipanteVidaHistorico), "TransferenciaId", "uniqueidentifier", true)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "TransferenciaId", "uniqueidentifier", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "VidaId", "uniqueidentifier", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "ProprietarioAtualUsuarioId", "uniqueidentifier", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "DestinatarioUsuarioId", "uniqueidentifier", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "DestinoProprietarioAtual", "tinyint", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "StatusTransferencia", "tinyint", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "DataCriacao", "datetime2(3)", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "DataExpiracao", "datetime2(3)", false)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "DataResposta", "datetime2(3)", true)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "DataCancelamento", "datetime2(3)", true)]
    [InlineData(typeof(TransferenciaPropriedadeVida), "MotivoCancelamento", "tinyint", true)]
    public void Colunas(Type tipo, string nome, string sql, bool nullable)
    {
        using var db = CriarContexto();
        var p = db.GetService<IDesignTimeModel>().Model.FindEntityType(tipo)!.FindProperty(nome)!;
        Assert.NotNull(p);
        Assert.Equal(sql, p.GetColumnType());
        Assert.Equal(nullable, p.IsNullable);
    }

    [Fact]
    public void ChavePrimariaEDefaults()
    {
        using var db = CriarContexto();
        var e = Entidade<TransferenciaPropriedadeVida>(db);
        Assert.Equal(11, e.GetProperties().Count());
        Assert.Equal("PK_TransferenciasPropriedade", e.FindPrimaryKey()!.GetName());
        Assert.Equal("TransferenciaId", Assert.Single(e.FindPrimaryKey()!.Properties).Name);
        Assert.Equal("NEWSEQUENTIALID()", Normalizar(e.FindProperty("TransferenciaId")!.GetDefaultValueSql()));
        Assert.Equal("SYSUTCDATETIME()", Normalizar(e.FindProperty("DataCriacao")!.GetDefaultValueSql()));
        Assert.Equal(1, Convert.ToInt32(e.FindProperty("StatusTransferencia")!.GetDefaultValue()));
    }

    [Theory]
    [InlineData(typeof(TransferenciaPropriedadeVida), "FK_TransferenciasPropriedade_Vida", "VidaId", "Vidas", "VidaId")]
    [InlineData(typeof(TransferenciaPropriedadeVida), "FK_TransferenciasPropriedade_Proprietario", "ProprietarioAtualUsuarioId", "Usuarios", "UsuarioId")]
    [InlineData(typeof(TransferenciaPropriedadeVida), "FK_TransferenciasPropriedade_Destinatario", "DestinatarioUsuarioId", "Usuarios", "UsuarioId")]
    [InlineData(typeof(ParticipanteVidaHistorico), "FK_ParticipantesHistorico_Transferencia", "TransferenciaId", "TransferenciasPropriedade", "TransferenciaId")]
    public void Relacionamentos(Type tipo, string nome, string coluna, string tabela, string chave)
    {
        using var db = CriarContexto();
        var fk = Assert.Single(db.GetService<IDesignTimeModel>().Model.FindEntityType(tipo)!.GetForeignKeys(), f => f.GetConstraintName() == nome);
        Assert.Equal(coluna, Assert.Single(fk.Properties).Name);
        Assert.Equal(tabela, fk.PrincipalEntityType.GetTableName());
        Assert.Equal(chave, Assert.Single(fk.PrincipalKey.Properties).Name);
        Assert.Equal(DeleteBehavior.NoAction, fk.DeleteBehavior);
        Assert.Equal(tipo != typeof(ParticipanteVidaHistorico), fk.IsRequired);
    }

    [Theory]
    [InlineData(typeof(ConviteVida), "IX_Convites_Vida_Email_UltimoEnvio", "VidaId,EmailDestinoNormalizado,DataUltimoEnvio", "A,A,D", false, "")]
    [InlineData(typeof(ConviteVida), "UX_Convites_Vida_Email_Pendente", "VidaId,EmailDestinoNormalizado", "A,A", true, "StatusConvite=1")]
    [InlineData(typeof(TransferenciaPropriedadeVida), "UX_TransferenciasPropriedade_Vida_Pendente", "VidaId", "A", true, "StatusTransferencia=1")]
    [InlineData(typeof(TransferenciaPropriedadeVida), "IX_TransferenciasPropriedade_Destinatario_Status", "DestinatarioUsuarioId,StatusTransferencia,DataExpiracao", "A,A,A", false, "")]
    [InlineData(typeof(TransferenciaPropriedadeVida), "IX_TransferenciasPropriedade_Vida_DataCriacao", "VidaId,DataCriacao", "A,D", false, "")]
    public void Indices(Type tipo, string nome, string colunas, string ordem, bool unico, string filtro)
    {
        using var db = CriarContexto();
        var i = Assert.Single(db.GetService<IDesignTimeModel>().Model.FindEntityType(tipo)!.GetIndexes(), x => x.GetDatabaseName() == nome);
        Assert.Equal(colunas, string.Join(",", i.Properties.Select(p => p.Name)));
        Assert.Equal(unico, i.IsUnique);
        Assert.Equal(Normalizar(filtro), Normalizar(i.GetFilter()));
        var d = i.IsDescending;
        Assert.Equal(ordem, string.Join(",", Enumerable.Range(0, i.Properties.Count).Select(k => d == null ? "A" : d.Count == 0 || d[k] ? "D" : "A")));
    }

    [Theory]
    [InlineData(typeof(TransferenciaPropriedadeVida), "CK_TransferenciasPropriedade_Usuarios", "ProprietarioAtualUsuarioId <> DestinatarioUsuarioId") ]
    [InlineData(typeof(TransferenciaPropriedadeVida), "CK_TransferenciasPropriedade_Destino", "DestinoProprietarioAtual IN (1,2,3)") ]
    [InlineData(typeof(TransferenciaPropriedadeVida), "CK_TransferenciasPropriedade_Status", "StatusTransferencia IN (1,2,3,4,5,6)") ]
    [InlineData(typeof(TransferenciaPropriedadeVida), "CK_TransferenciasPropriedade_Datas", "DataExpiracao > DataCriacao AND (DataResposta IS NULL OR (DataResposta >= DataCriacao AND DataResposta < DataExpiracao)) AND (DataCancelamento IS NULL OR DataCancelamento >= DataCriacao)") ]
    [InlineData(typeof(TransferenciaPropriedadeVida), "CK_TransferenciasPropriedade_Motivo", "MotivoCancelamento IS NULL OR MotivoCancelamento IN (1,2,3,4,5)") ]
    [InlineData(typeof(TransferenciaPropriedadeVida), "CK_TransferenciasPropriedade_Consistencia", "(StatusTransferencia IN (1,4) AND DataResposta IS NULL AND DataCancelamento IS NULL AND MotivoCancelamento IS NULL) OR (StatusTransferencia IN (2,3) AND DataResposta IS NOT NULL AND DataCancelamento IS NULL AND MotivoCancelamento IS NULL) OR (StatusTransferencia = 5 AND DataResposta IS NULL AND DataCancelamento IS NOT NULL AND MotivoCancelamento IS NOT NULL AND MotivoCancelamento = 1) OR (StatusTransferencia = 6 AND DataResposta IS NULL AND DataCancelamento IS NOT NULL AND MotivoCancelamento IS NOT NULL AND MotivoCancelamento IN (2,3,4,5))") ]
    [InlineData(typeof(ParticipanteVidaHistorico), "CK_ParticipantesHistorico_TipoEvento", "TipoEvento IN (1,2,3,4,5,6,7,8,9,10,11,12,13,14)")]
    public void Constraints(Type tipo, string nome, string expressao)
    {
        using var db = CriarContexto();
        var c = Assert.Single(db.GetService<IDesignTimeModel>().Model.FindEntityType(tipo)!.GetCheckConstraints(), x => x.Name == nome);
        Assert.Equal(Normalizar(expressao), Normalizar(c.Sql));
    }

    [Theory]
    [InlineData(typeof(DestinoProprietarioTransferenciaEnum), "PermanecerEditor", 1)]
    [InlineData(typeof(DestinoProprietarioTransferenciaEnum), "PermanecerLeitor", 2)]
    [InlineData(typeof(DestinoProprietarioTransferenciaEnum), "SairDaVida", 3)]
    [InlineData(typeof(StatusTransferenciaVidaEnum), "Pendente", 1)]
    [InlineData(typeof(StatusTransferenciaVidaEnum), "Aceita", 2)]
    [InlineData(typeof(StatusTransferenciaVidaEnum), "Recusada", 3)]
    [InlineData(typeof(StatusTransferenciaVidaEnum), "Expirada", 4)]
    [InlineData(typeof(StatusTransferenciaVidaEnum), "Cancelada", 5)]
    [InlineData(typeof(StatusTransferenciaVidaEnum), "Revogada", 6)]
    [InlineData(typeof(MotivoCancelamentoTransferenciaVidaEnum), "CancelamentoPeloProprietario", 1)]
    [InlineData(typeof(MotivoCancelamentoTransferenciaVidaEnum), "DestinatarioRemovido", 2)]
    [InlineData(typeof(MotivoCancelamentoTransferenciaVidaEnum), "SaidaVoluntariaDestinatario", 3)]
    [InlineData(typeof(MotivoCancelamentoTransferenciaVidaEnum), "VidaInativada", 4)]
    [InlineData(typeof(MotivoCancelamentoTransferenciaVidaEnum), "VidaEncaminhadaParaLixeira", 5)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ConviteEnviado", 1)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ConviteAceito", 2)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ConviteRecusado", 3)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ParticipanteRemovido", 4)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "SaidaVoluntaria", 5)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "PapelAlterado", 6)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "PropriedadeTransferida", 7)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ConviteRevogado", 8)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ParticipacaoReativada", 9)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ProprietarioInicialCriado", 10)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "ConviteReenviado", 11)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "TransferenciaSolicitada", 12)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "TransferenciaRecusada", 13)]
    [InlineData(typeof(TipoEventoParticipanteVidaEnum), "TransferenciaCancelada", 14)]
    public void ValoresEnums(Type tipo, string nome, int valor)
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(tipo));
        Assert.Equal(valor, Convert.ToInt32(Enum.Parse(tipo, nome)));
    }
}
