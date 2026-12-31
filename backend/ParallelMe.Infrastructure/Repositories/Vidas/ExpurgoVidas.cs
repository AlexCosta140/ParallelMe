using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record VidaNaFilaExpurgo(Guid VidaId, Guid SolicitanteId, DateTimeOffset SolicitadoEm, DateTimeOffset Prazo, string Estado);
public sealed record ComprovanteExpurgoVida(Guid VidaId, DateTimeOffset Prazo, DateTimeOffset ConcluidoEm,
    int Historias, int Memorias, int Conversas, int Arquivos, int ObjetosPendentes);
public sealed record ExpurgoVidaAdministrativo(Guid VidaId, Guid SolicitanteId, Guid? OperadorId,
    DateTimeOffset Prazo, DateTimeOffset ConcluidoEm, int Historias, int Memorias, int Conversas, int Arquivos, int ObjetosPendentes);
public sealed record ResumoExpurgoVidas(int EmRecuperacao, int Aptos, int Impedidos, int ComObjetosPendentes);

public sealed class ExpurgoVidas(ParallelMeDbContext db)
{
    private const string Consultar = "PRIVACIDADE.CONSULTAR_EXPURGOS_VIDAS";

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Consultar})
            """).AnyAsync(ct);

    public Task<List<VidaNaFilaExpurgo>> FilaAsync(string? estado, int pagina, CancellationToken ct)
        => Fila().Where(v => estado == null || v.Estado == estado).OrderBy(v => v.Prazo).ThenBy(v => v.VidaId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<VidaNaFilaExpurgo>> ImpedimentosAsync(int pagina, CancellationToken ct)
        => Fila().Where(v => v.Estado != "EM_RECUPERACAO" && v.Estado != "APTO").OrderBy(v => v.Prazo).ThenBy(v => v.VidaId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<VidaNaFilaExpurgo?> PendenteAsync(Guid vida, Guid? solicitante, CancellationToken ct)
        => Fila().SingleOrDefaultAsync(v => v.VidaId == vida && (solicitante == null || v.SolicitanteId == solicitante), ct);

    public Task<List<ComprovanteExpurgoVida>> ComprovantesAsync(Guid usuario, int pagina, CancellationToken ct)
        => Registros().Where(r => r.SolicitanteId == usuario).OrderByDescending(c => c.ConcluidoEm).ThenBy(c => c.VidaId)
            .Skip((pagina - 1) * 30).Take(30).Select(ProjecaoComprovante).ToListAsync(ct);

    public Task<ComprovanteExpurgoVida?> ComprovanteAsync(Guid usuario, Guid vida, CancellationToken ct)
        => Registros().Where(r => r.SolicitanteId == usuario && r.VidaId == vida)
            .Select(ProjecaoComprovante).SingleOrDefaultAsync(ct);

    public Task<List<ExpurgoVidaAdministrativo>> RegistrosAsync(int pagina, CancellationToken ct)
        => Registros().OrderByDescending(c => c.ConcluidoEm).ThenBy(c => c.VidaId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<ExpurgoVidaAdministrativo?> RegistroAsync(Guid vida, CancellationToken ct)
        => Registros().SingleOrDefaultAsync(c => c.VidaId == vida, ct);

    public Task<ResumoExpurgoVidas> ResumoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<ResumoExpurgoVidas>("""
            SELECT COUNT(CASE WHEN Estado = 'EM_RECUPERACAO' THEN 1 END) AS EmRecuperacao,
                COUNT(CASE WHEN Estado = 'APTO' THEN 1 END) AS Aptos,
                COUNT(CASE WHEN Estado NOT IN ('EM_RECUPERACAO','APTO') THEN 1 END) AS Impedidos,
                (SELECT COUNT(DISTINCT o.VidaId) FROM vidas.ExpurgosVidaObjetos o
                    JOIN armazenamento.ExclusoesNuvem n ON n.ChaveNuvem = o.ChaveNuvem) AS ComObjetosPendentes
            FROM vidas.FilaExpurgosVida
            """).SingleAsync(ct);

    public async Task<string> ProcessarAsync(Guid vida, Guid? operador, CancellationToken ct)
    {
        var resultado = await db.Database.SqlQuery<string>($"""
            DECLARE @VidaId uniqueidentifier = {vida};
            DECLARE @OperadorId uniqueidentifier = {operador};

            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            IF @@TRANCOUNT <> 0 THROW 51003, 'O expurgo exige transação própria.', 1;

            BEGIN TRY
                BEGIN TRANSACTION;
                IF @OperadorId IS NOT NULL AND (
                    NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@OperadorId, 'PRIVACIDADE.CONSULTAR_EXPURGOS_VIDAS')) OR
                    NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@OperadorId, 'PRIVACIDADE.PROCESSAR_EXPURGOS_VIDAS')))
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT 'PROIBIDO' AS [Value];
                    RETURN;
                END;

                DECLARE @solicitante uniqueidentifier, @prazo datetime2(3), @agora datetime2(3) = SYSUTCDATETIME();
                SELECT @solicitante = ExclusaoSolicitadaPorUsuarioId, @prazo = ExclusaoDefinitivaPrevistaEm
                FROM vidas.Vidas WITH (UPDLOCK,HOLDLOCK) WHERE VidaId = @VidaId AND StatusVida = 3;
                IF EXISTS (SELECT 1 FROM vidas.ExpurgosVida WHERE VidaId = @VidaId)
                BEGIN
                    COMMIT TRANSACTION;
                    SELECT 'CONCLUIDO' AS [Value];
                    RETURN;
                END;

                DECLARE @estado varchar(32);
                SELECT @estado = Estado FROM vidas.FilaExpurgosVida WHERE VidaId = @VidaId;
                IF @solicitante IS NULL OR @estado IS NULL OR @estado <> 'APTO' OR @prazo > @agora
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT COALESCE(@estado, 'AUSENTE') AS [Value];
                    RETURN;
                END;

                DECLARE @conversas TABLE (Id uniqueidentifier PRIMARY KEY);
                DECLARE @mensagens TABLE (Id uniqueidentifier PRIMARY KEY);
                DECLARE @copias TABLE (Id uniqueidentifier PRIMARY KEY);
                DECLARE @historias TABLE (Id uniqueidentifier PRIMARY KEY);
                DECLARE @memorias TABLE (Id uniqueidentifier PRIMARY KEY);
                DECLARE @sugestoes TABLE (Id uniqueidentifier PRIMARY KEY);
                DECLARE @arquivos TABLE (Id uniqueidentifier PRIMARY KEY, Titular uniqueidentifier, Bytes bigint, Cobrado bit, ChaveNuvem uniqueidentifier NULL);
                INSERT @conversas SELECT ConversaId FROM ia.Conversas WHERE VidaId = @VidaId;
                INSERT @mensagens SELECT MensagemId FROM ia.Mensagens WHERE ConversaId IN (SELECT Id FROM @conversas);
                INSERT @copias SELECT CompartilhamentoId FROM ia.ConversaCompartilhamentos WHERE ConversaId IN (SELECT Id FROM @conversas);
                INSERT @historias SELECT HistoriaId FROM vidas.Historias WHERE VidaId = @VidaId;
                INSERT @memorias SELECT MemoriaId FROM memorias.Memorias WHERE VidaId = @VidaId;
                INSERT @sugestoes SELECT SugestaoMemoriaId FROM memorias.SugestoesMemoria WHERE VidaId = @VidaId;

                INSERT @arquivos
                SELECT a.ArquivoId, a.UsuarioProprietarioId, a.TamanhoBytes,
                    CONVERT(bit, CASE WHEN a.StatusArquivo IN ('ATIVO','NA_LIXEIRA') THEN 1 ELSE 0 END), c.ChaveNuvem
                FROM armazenamento.Arquivos a WITH (UPDLOCK,HOLDLOCK)
                LEFT JOIN armazenamento.ConteudosArquivos c WITH (UPDLOCK,HOLDLOCK) ON c.ArquivoId = a.ArquivoId
                WHERE a.StatusArquivo IN ('ATIVO','NA_LIXEIRA','FALHA') AND a.ProvedorArmazenamento = 'SQL_SERVER'
                    AND (EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos l WHERE l.ArquivoId = a.ArquivoId AND l.VidaId = @VidaId)
                         OR EXISTS (SELECT 1 FROM ia.AnexosMensagem x WHERE x.ArquivoId = a.ArquivoId
                             AND x.MensagemId IN (SELECT Id FROM @mensagens)))
                    AND NOT EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos l WITH (UPDLOCK,HOLDLOCK)
                        WHERE l.ArquivoId = a.ArquivoId AND l.VidaId <> @VidaId AND l.DataDesvinculo IS NULL);

                INSERT vidas.ExpurgosVida (VidaId, SolicitanteId, OperadorId, Prazo, ConcluidoEm, Historias, Memorias, Conversas, Arquivos)
                SELECT @VidaId, @solicitante, @OperadorId, @prazo, @agora, (SELECT COUNT(*) FROM @historias),
                    (SELECT COUNT(*) FROM @memorias), (SELECT COUNT(*) FROM @conversas), (SELECT COUNT(*) FROM @arquivos);
                INSERT vidas.ExpurgosVidaObjetos (VidaId, ChaveNuvem)
                SELECT DISTINCT @VidaId, ChaveNuvem FROM @arquivos WHERE ChaveNuvem IS NOT NULL;

                -- O gatilho do armazenamento inclui os objetos externos na fila durável de exclusão.
                DELETE armazenamento.ConteudosArquivos WHERE ArquivoId IN (SELECT Id FROM @arquivos);
                UPDATE a SET StatusArquivo = 'EXCLUIDO', DataExclusaoDefinitiva = @agora,
                    NomeOriginal = N'Arquivo excluído', NomeArmazenado = CONVERT(varchar(36), a.ArquivoId),
                    Extensao = NULL, HashConteudo = NULL, Container = NULL,
                    ChaveObjeto = CONCAT('expurgado/', CONVERT(varchar(36), a.ArquivoId)), ContentType = 'application/octet-stream'
                FROM armazenamento.Arquivos a JOIN @arquivos x ON x.Id = a.ArquivoId;
                UPDATE l SET StatusItem = 'EXCLUIDO_DEFINITIVAMENTE', DataExclusaoDefinitiva = @agora
                FROM armazenamento.Lixeira l JOIN @arquivos x ON x.Id = l.ArquivoId WHERE l.StatusItem = 'NA_LIXEIRA';
                DELETE armazenamento.VinculosArquivos WHERE VidaId = @VidaId OR ArquivoId IN (SELECT Id FROM @arquivos);
                UPDATE c SET EspacoUtilizadoBytes = CASE WHEN c.EspacoUtilizadoBytes >= x.Bytes THEN c.EspacoUtilizadoBytes - x.Bytes ELSE 0 END
                FROM armazenamento.CiclosArmazenamento c
                JOIN (SELECT Titular, SUM(Bytes) AS Bytes FROM @arquivos WHERE Cobrado = 1 GROUP BY Titular) x ON x.Titular = c.UsuarioId
                WHERE c.StatusCiclo = 'ATIVO' AND c.FimCiclo > @agora;
                INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, TipoMovimentacao, QuantidadeBytes)
                SELECT Titular, Id, 'EXPURGO', Bytes FROM @arquivos WHERE Cobrado = 1;

                DELETE ia.MemoriasUtilizadasMensagem WHERE MensagemId IN (SELECT Id FROM @mensagens) OR MemoriaId IN (SELECT Id FROM @memorias);
                DELETE ia.MemoriasExcluidasConversa WHERE ConversaId IN (SELECT Id FROM @conversas) OR MemoriaId IN (SELECT Id FROM @memorias);
                DELETE memorias.SugestaoMemoriaFontes WHERE SugestaoMemoriaId IN (SELECT Id FROM @sugestoes)
                    OR ConversaId IN (SELECT Id FROM @conversas) OR MensagemId IN (SELECT Id FROM @mensagens);
                DELETE ia.ConversaCompartilhamentoDestinatarios WHERE CompartilhamentoId IN (SELECT Id FROM @copias);
                DELETE ia.ConversaCompartilhamentoMensagens WHERE CompartilhamentoId IN (SELECT Id FROM @copias);
                DELETE ia.ConversaCompartilhamentos WHERE CompartilhamentoId IN (SELECT Id FROM @copias);
                DELETE ia.ConfiguracoesPersonalidadeEscopo WHERE VidaId = @VidaId OR ConversaId IN (SELECT Id FROM @conversas);
                DELETE ia.HistoricoPersonalidadeEscopo WHERE VidaId = @VidaId OR ConversaId IN (SELECT Id FROM @conversas);
                DELETE ia.Mensagens WHERE MensagemId IN (SELECT Id FROM @mensagens);
                DELETE ia.Conversas WHERE ConversaId IN (SELECT Id FROM @conversas);
                DELETE ia.PastasConversas WHERE VidaId = @VidaId;
                DELETE memorias.SugestoesMemoria WHERE SugestaoMemoriaId IN (SELECT Id FROM @sugestoes);
                DELETE memorias.MemoriaHistorico WHERE MemoriaId IN (SELECT Id FROM @memorias);
                DELETE memorias.Memorias WHERE MemoriaId IN (SELECT Id FROM @memorias);
                DELETE memorias.Categorias WHERE VidaId = @VidaId;
                DELETE vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT Id FROM @historias);
                DELETE vidas.Historias WHERE HistoriaId IN (SELECT Id FROM @historias);
                DELETE vidas.CategoriasHistoria WHERE VidaId = @VidaId;

                -- Missões reais pertencem à conta, portanto a origem é desvinculada.
                UPDATE m SET AlternativaOrigemId = NULL, DataAlteracao = @agora
                FROM usuarios.MissoesReais m JOIN vidas.AlternativasBifurcacao a
                    ON a.AlternativaId = m.AlternativaOrigemId AND a.UsuarioId = m.UsuarioId
                JOIN vidas.Bifurcacoes b ON b.BifurcacaoId = a.BifurcacaoId AND b.UsuarioId = a.UsuarioId WHERE b.VidaId = @VidaId;
                DELETE a FROM vidas.AlternativasBifurcacao a JOIN vidas.Bifurcacoes b
                    ON b.BifurcacaoId = a.BifurcacaoId AND b.UsuarioId = a.UsuarioId WHERE b.VidaId = @VidaId;
                DELETE vidas.Bifurcacoes WHERE VidaId = @VidaId;

                UPDATE notificacoes.EmailOutbox SET DestinoCifrado = 0x, AssuntoCifrado = 0x, CorpoCifrado = 0x,
                    CodigoUltimaFalha = NULL, MensagemUltimaFalha = NULL, DataAlteracao = @agora,
                    StatusProcessamento = CASE WHEN StatusProcessamento IN ('PENDENTE','PROCESSANDO')
                        THEN 'CANCELADO' ELSE StatusProcessamento END
                WHERE TipoMensagem = 'CONVITE_VIDA' AND EmailOutboxId IN (SELECT ConviteId FROM vidas.Convites WHERE VidaId = @VidaId);
                UPDATE vidas.ParticipantesHistorico SET EmailAfetado = NULL, DadosEvento = NULL, ConviteId = NULL
                WHERE VidaId = @VidaId;
                DELETE vidas.Convites WHERE VidaId = @VidaId;
                DELETE vidas.Participantes WHERE VidaId = @VidaId;
                UPDATE vidas.Vidas SET Nome = N'Vida excluída', Descricao = NULL, ImagemCapaUrl = NULL, Icone = NULL,
                    Cor = NULL, CategoriaVidaId = NULL, StatusVida = 4, DataAlteracao = @agora
                WHERE VidaId = @VidaId;

                COMMIT TRANSACTION;
                SELECT 'CONCLUIDO' AS [Value];
            END TRY
            BEGIN CATCH
                IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH;
            """).ToListAsync(ct);
        return resultado.Single();
    }

    private IQueryable<VidaNaFilaExpurgo> Fila() => db.Database.SqlQueryRaw<VidaNaFilaExpurgo>("""
        SELECT VidaId, SolicitanteId, TODATETIMEOFFSET(SolicitadoEm, '+00:00') AS SolicitadoEm,
            TODATETIMEOFFSET(Prazo, '+00:00') AS Prazo, Estado FROM vidas.FilaExpurgosVida
        """);

    private static readonly System.Linq.Expressions.Expression<Func<ExpurgoVidaAdministrativo, ComprovanteExpurgoVida>>
        ProjecaoComprovante = r => new(r.VidaId, r.Prazo, r.ConcluidoEm,
            r.Historias, r.Memorias, r.Conversas, r.Arquivos, r.ObjetosPendentes);

    private IQueryable<ExpurgoVidaAdministrativo> Registros() => db.Database.SqlQueryRaw<ExpurgoVidaAdministrativo>("""
        SELECT e.VidaId, e.SolicitanteId, e.OperadorId, TODATETIMEOFFSET(e.Prazo, '+00:00') AS Prazo,
            TODATETIMEOFFSET(e.ConcluidoEm, '+00:00') AS ConcluidoEm, e.Historias, e.Memorias, e.Conversas, e.Arquivos,
            (SELECT COUNT(*) FROM vidas.ExpurgosVidaObjetos o JOIN armazenamento.ExclusoesNuvem n
                ON n.ChaveNuvem = o.ChaveNuvem WHERE o.VidaId = e.VidaId) AS ObjetosPendentes
        FROM vidas.ExpurgosVida e
        """);
}
