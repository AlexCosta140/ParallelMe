using Microsoft.EntityFrameworkCore;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed partial class ExportacoesDadosPessoais
{
    private sealed record ChatExportado(long MensagemId, Guid ChatId, Guid VidaId, string Texto, DateTimeOffset EnviadaEm);
    private sealed record ComentarioExportado(Guid ComentarioId, Guid? HistoriaId, Guid? MemoriaId, string Texto,
        DateTimeOffset CriadoEm, DateTimeOffset? EditadoEm);
    private sealed record NotificacaoExportada(Guid NotificacaoId, string Tipo, string Titulo, string Mensagem,
        bool Lida, bool Arquivada, DateTimeOffset CriadaEm, DateTimeOffset? LidaEm);
    private sealed record PreferenciaNotificacaoExportada(string Tipo, string Canal, bool Habilitada, DateTimeOffset AlteradaEm);

    private async Task<IReadOnlyList<ChatExportado>> ChatsAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<ChatExportado>($"""
            SELECT m.MensagemId, m.ChatId, c.VidaId, m.Texto, TODATETIMEOFFSET(m.EnviadaEm, '+00:00') AS EnviadaEm
            FROM vidas.MensagensChatVida m JOIN vidas.ChatsVida c ON c.ChatId = m.ChatId
            WHERE m.AutorId = {usuario}
            ORDER BY m.MensagemId DESC
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<ComentarioExportado>> ComentariosAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<ComentarioExportado>($"""
            SELECT ComentarioId, HistoriaId, MemoriaId, Texto, TODATETIMEOFFSET(CriadoEm, '+00:00') AS CriadoEm,
                TODATETIMEOFFSET(EditadoEm, '+00:00') AS EditadoEm
            FROM vidas.ComentariosConteudo
            WHERE AutorId = {usuario} AND Excluido = 0
            ORDER BY CriadoEm DESC, ComentarioId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<NotificacaoExportada>> NotificacoesAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<NotificacaoExportada>($"""
            SELECT n.NotificacaoId, t.Codigo AS Tipo, n.Titulo, n.Mensagem, n.Lida, n.Arquivada,
                TODATETIMEOFFSET(n.DataCriacao, '+00:00') AS CriadaEm, TODATETIMEOFFSET(n.DataLeitura, '+00:00') AS LidaEm
            FROM notificacoes.Notificacoes n JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId
            WHERE n.UsuarioId = {usuario} AND (n.DataExpiracao IS NULL OR n.DataExpiracao > SYSUTCDATETIME())
            ORDER BY n.DataCriacao DESC, n.NotificacaoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<PreferenciaNotificacaoExportada>> PreferenciasNotificacoesAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<PreferenciaNotificacaoExportada>($"""
            SELECT t.Codigo AS Tipo, c.Codigo AS Canal, p.Habilitada, TODATETIMEOFFSET(p.DataAlteracao, '+00:00') AS AlteradaEm
            FROM notificacoes.PreferenciasUsuario p
            JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = p.TipoNotificacaoId
            JOIN notificacoes.Canais c ON c.CanalNotificacaoId = p.CanalNotificacaoId
            WHERE p.UsuarioId = {usuario}
            ORDER BY c.Codigo, t.Codigo
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private sealed record ProgressoExportado(string Etapa, string Versao, string Status, short QuantidadeReaberturas,
        DateTimeOffset? IniciadaEm, DateTimeOffset? ConcluidaEm, DateTimeOffset? IgnoradaEm, DateTimeOffset? ReabertaEm);
    private sealed record SessaoExportada(Guid SessaoId, string Status, string? UserAgent, DateTimeOffset CriadaEm,
        DateTimeOffset UltimaAtividade, DateTimeOffset ExpiraEm, DateTimeOffset? EncerradaEm);
    private sealed record IdentidadeExportada(string Provedor, bool Ativa, DateTimeOffset VinculadaEm, DateTimeOffset? UltimoUsoEm);

    private async Task<IReadOnlyList<ProgressoExportado>> OnboardingAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<ProgressoExportado>($"""
            SELECT e.Codigo AS Etapa, e.Versao, p.Status, p.QuantidadeReaberturas,
                TODATETIMEOFFSET(p.DataInicio, '+00:00') AS IniciadaEm,
                TODATETIMEOFFSET(p.DataConclusao, '+00:00') AS ConcluidaEm,
                TODATETIMEOFFSET(p.DataIgnorada, '+00:00') AS IgnoradaEm,
                TODATETIMEOFFSET(p.DataReabertura, '+00:00') AS ReabertaEm
            FROM usuarios.ProgressoOnboarding p JOIN usuarios.EtapasOnboarding e ON e.EtapaOnboardingId = p.EtapaOnboardingId
            WHERE p.UsuarioId = {usuario}
            ORDER BY e.Codigo, e.Versao, p.ProgressoOnboardingId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<SessaoExportada>> SessoesAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<SessaoExportada>($"""
            SELECT SessaoId, StatusSessao AS Status, UserAgent, TODATETIMEOFFSET(DataCriacao, '+00:00') AS CriadaEm,
                TODATETIMEOFFSET(UltimaAtividade, '+00:00') AS UltimaAtividade,
                TODATETIMEOFFSET(DataExpiracao, '+00:00') AS ExpiraEm, TODATETIMEOFFSET(DataEncerramento, '+00:00') AS EncerradaEm
            FROM seguranca.Sessoes WHERE UsuarioId = {usuario}
            ORDER BY DataCriacao DESC, SessaoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<IdentidadeExportada>> IdentidadesExternasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<IdentidadeExportada>($"""
            SELECT CASE Provedor WHEN 1 THEN 'google' WHEN 2 THEN 'apple' END AS Provedor, Ativa,
                TODATETIMEOFFSET(DataVinculacao, '+00:00') AS VinculadaEm, TODATETIMEOFFSET(DataUltimoUso, '+00:00') AS UltimoUsoEm
            FROM usuarios.IdentidadesExternas WHERE UsuarioId = {usuario}
            ORDER BY DataVinculacao DESC, IdentidadeExternaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private sealed record AvatarExportado(Guid OperacaoId, Guid VidaId, string Estilo, string Estado,
        DateTimeOffset ConsentidoEm, DateTimeOffset ExpiraEm);

    private async Task<IReadOnlyList<AvatarExportado>> AvataresAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<AvatarExportado>($"""
            SELECT OperacaoId, VidaId, Estilo, Estado, TODATETIMEOFFSET(ConsentidoEm, '+00:00') AS ConsentidoEm,
                TODATETIMEOFFSET(ExpiraEm, '+00:00') AS ExpiraEm
            FROM ia.AvataresPrivados WHERE UsuarioId = {usuario} AND ExpiraEm > SYSUTCDATETIME()
            ORDER BY ConsentidoEm DESC, OperacaoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
}
