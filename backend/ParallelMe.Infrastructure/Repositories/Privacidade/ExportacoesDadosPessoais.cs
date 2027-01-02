using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Repositories.Seguranca;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed partial class ExportacoesDadosPessoais(ParallelMeDbContext db, IPasswordHasher hasher,
    IUsuarioRepository usuarios, IAceitesPoliticas aceites, IDireitosTitular direitos, IConsultasComerciais comercial,
    IPreferenciasUsuarioRepository preferenciasConta)
    : IExportacoesDadosPessoais
{
    private const int TamanhoPagina = 30;
    private const int ValidadeMinutos = 15;

    private sealed record HistoriaExportada(Guid HistoriaId, Guid VidaId, string Titulo, string Conteudo,
        DateTime? DataAcontecimento, byte Visibilidade, DateTime DataCriacao, DateTime? DataAlteracao);
    private sealed record MemoriaExportada(Guid MemoriaId, Guid VidaId, string Titulo, string Conteudo,
        byte Importancia, byte Origem, byte Visibilidade, DateTime DataCriacao, DateTime? DataAlteracao);

    private sealed record MensagemExportada(Guid MensagemId, Guid ConversaId, Guid VidaId,
        long NumeroSequencial, string Conteudo, DateTime DataCriacao);
    private sealed record RegistroSuporteExportado(Guid ChamadoId, Guid? MensagemId, long NumeroProtocolo,
        string Assunto, string Tipo, string Conteudo, DateTime DataCriacao);
    private sealed record ArquivoExportado(Guid ArquivoId, string NomeOriginal, string ContentType,
        long TamanhoBytes, string StatusArquivo, DateTime DataUpload);

    private IQueryable<ExportacaoDadosPessoais> DaConta(Guid usuario, Guid sessao) => db.Database.SqlQuery<ExportacaoDadosPessoais>($"""
        SELECT e.ExportacaoId, e.CriadaEm, e.ExpiraEm, e.RevogadaEm,
            CONVERT(varchar(12), CASE WHEN e.RevogadaEm IS NOT NULL THEN 'REVOGADA'
                WHEN e.ExpiraEm <= SYSUTCDATETIME() OR s.StatusSessao <> {Sessao.StatusAtiva}
                    OR s.DataExpiracao <= SYSUTCDATETIME() THEN 'EXPIRADA' ELSE 'DISPONIVEL' END) AS Status,
            CONVERT(bit, CASE WHEN e.SessaoId = {sessao} THEN 1 ELSE 0 END) AS NestaSessao
        FROM privacidade.ExportacoesDadosPessoais e
        JOIN seguranca.Sessoes s ON s.SessaoId = e.SessaoId AND s.UsuarioId = e.UsuarioId
        WHERE e.UsuarioId = {usuario}
        """);

    public async Task<ExportacaoDadosPessoais?> AutorizarAsync(Guid usuario, Guid sessao, string senha, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sessaoAtual = await ReautenticacaoConta.VerificarAsync(db, hasher, usuario, sessao, senha, ct);
        if (sessaoAtual is null)
            return null;

        var agora = DateTime.UtcNow;
        var validade = agora.AddMinutes(ValidadeMinutos);
        var expira = validade < sessaoAtual.DataExpiracao ? validade : sessaoAtual.DataExpiracao;
        if (expira - agora < TimeSpan.FromSeconds(1))
            return null;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.ExportacoesDadosPessoais SET RevogadaEm = {agora}
            WHERE UsuarioId = {usuario} AND SessaoId = {sessao} AND ExpiraEm > {agora} AND RevogadaEm IS NULL;
            """, ct);
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.ExportacoesDadosPessoais (ExportacaoId, UsuarioId, SessaoId, CriadaEm, ExpiraEm)
            VALUES ({id}, {usuario}, {sessao}, {agora}, {expira});
            """, ct);
        var registrada = await DaConta(usuario, sessao).SingleAsync(e => e.ExportacaoId == id, ct);
        await tx.CommitAsync(ct);
        return registrada;
    }

    public async Task<IReadOnlyList<ExportacaoDadosPessoais>> ListarAsync(Guid usuario, Guid sessao, int pagina, CancellationToken ct)
        => await DaConta(usuario, sessao).OrderByDescending(e => e.CriadaEm).ThenByDescending(e => e.ExportacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<ExportacaoDadosPessoais?> ObterAsync(Guid usuario, Guid sessao, Guid id, CancellationToken ct)
        => DaConta(usuario, sessao).SingleOrDefaultAsync(e => e.ExportacaoId == id, ct);

    public async Task<bool> RevogarAsync(Guid usuario, Guid id, CancellationToken ct)
        => await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.ExportacoesDadosPessoais
            SET RevogadaEm = CASE WHEN ExpiraEm > SYSUTCDATETIME()
                THEN COALESCE(RevogadaEm, SYSUTCDATETIME()) ELSE RevogadaEm END
            WHERE ExportacaoId = {id} AND UsuarioId = {usuario};
            """, ct) == 1;

    public async Task<PaginaDadosPessoais?> ExportarAsync(Guid usuario, Guid sessao, Guid id,
        SecaoDadosPessoais secao, int pagina, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var agora = DateTime.UtcNow;
        if (!await new SegurancaVida(db).Elegiveis(usuario).AnyAsync(ct) ||
            !await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value]
                FROM privacidade.ExportacoesDadosPessoais e
                JOIN seguranca.Sessoes s ON s.SessaoId = e.SessaoId AND s.UsuarioId = e.UsuarioId
                WHERE e.ExportacaoId = {id} AND e.UsuarioId = {usuario} AND e.SessaoId = {sessao}
                    AND e.RevogadaEm IS NULL AND e.ExpiraEm > {agora}
                    AND s.StatusSessao = {Sessao.StatusAtiva} AND s.DataExpiracao > {agora}
                """).AnyAsync(ct))
            return null;

        var (nome, dados) = secao switch
        {
            SecaoDadosPessoais.Perfil => ("perfil", await usuarios.ObterPerfilAsync(usuario, ct) as object),
            SecaoDadosPessoais.AceitesConsentimentos => ("aceites-e-consentimentos", (object) new
            {
                aceites = await aceites.HistoricoAsync(usuario, pagina, ct),
                consentimentos = await direitos.ConsentimentosAsync(usuario, pagina, ct)
            }),
            SecaoDadosPessoais.Historias => ("historias", await HistoriasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Memorias => ("memorias", await MemoriasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Pagamentos => ("pagamentos", await comercial.PagamentosAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Solicitacoes => ("solicitacoes", await direitos.ListarAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Conversas => ("conversas", await ConversasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Suporte => ("suporte", await SuporteAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Arquivos => ("arquivos", await ArquivosAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Chats => ("chats", await ChatsAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Comentarios => ("comentarios", await ComentariosAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Notificacoes => ("notificacoes", await NotificacoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.PreferenciasNotificacoes => ("preferencias-notificacoes", await PreferenciasNotificacoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.PreferenciasConta => ("preferencias-conta", await preferenciasConta.ObterAsync(usuario, ct) as object),
            SecaoDadosPessoais.Onboarding => ("onboarding", await OnboardingAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Sessoes => ("sessoes", await SessoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.IdentidadesExternas => ("identidades-externas", await IdentidadesExternasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Assinatura => ("assinatura", new { assinatura = await comercial.AssinaturaAsync(usuario, ct) }),
            SecaoDadosPessoais.Creditos => ("creditos", new
            {
                saldo = await comercial.SaldoCreditosAsync(usuario, ct),
                consumo = await comercial.ConsumoAsync(usuario, pagina, ct)
            }),
            SecaoDadosPessoais.Armazenamento => ("armazenamento", new { cota = await comercial.ArmazenamentoAsync(usuario, ct) }),
            SecaoDadosPessoais.Avatares => ("avatares", await AvataresAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Missoes => ("missoes", await MissoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.EtapasMissoes => ("etapas-missoes", await EtapasMissoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Bifurcacoes => ("bifurcacoes", await BifurcacoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Alternativas => ("alternativas", await AlternativasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Colecoes => ("colecoes", await ColecoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.ItensColecoes => ("itens-colecoes", await ItensColecoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.HistoricoHistorias => ("historico-historias", await HistoricoHistoriasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.HistoricoMemorias => ("historico-memorias", await HistoricoMemoriasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.HistoricoBifurcacoes => ("historico-bifurcacoes", await HistoricoBifurcacoesAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.HistoricoAlternativas => ("historico-alternativas", await HistoricoAlternativasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Marcos => ("marcos", await MarcosAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.AgendaPessoal => ("agenda-pessoal", await AgendaAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.AvisosVistosAgenda => ("avisos-vistos-agenda", await AvisosVistosAgendaAsync(usuario, pagina, ct)),
            _ => throw new ArgumentOutOfRangeException(nameof(secao))
        };
        await tx.CommitAsync(ct);
        return dados is null ? null : new(id, nome, pagina, dados);
    }

    private sealed record ItemAgendaExportado(Guid ItemAgendaId, string Titulo, string Anotacao,
        DateOnly? DataInicial, TimeOnly? Horario, string? Fuso, string Repeticao, DateTimeOffset AlteradoEm);
    private sealed record AvisoVistoAgendaExportado(Guid ItemAgendaId, string Titulo, DateOnly Dia, DateTimeOffset VistoEm);

    private async Task<IReadOnlyList<ItemAgendaExportado>> AgendaAsync(Guid usuario, int pagina, CancellationToken ct)
    {
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] WHERE OBJECT_ID(N'usuarios.ItensAgendaPessoal', N'U') IS NOT NULL
            """).AnyAsync(ct))
            return [];

        return await db.Database.SqlQuery<ItemAgendaExportado>($"""
            SELECT ItemAgendaId, Titulo, Anotacao, DataInicial, Horario, Fuso, Repeticao, AlteradoEm
            FROM usuarios.ItensAgendaPessoal WHERE UsuarioId = {usuario}
            ORDER BY AlteradoEm DESC, ItemAgendaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
    }

    private async Task<IReadOnlyList<AvisoVistoAgendaExportado>> AvisosVistosAgendaAsync(Guid usuario, int pagina, CancellationToken ct)
    {
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] WHERE OBJECT_ID(N'usuarios.OcorrenciasVistasAgendaPessoal', N'U') IS NOT NULL
            """).AnyAsync(ct))
            return [];

        return await db.Database.SqlQuery<AvisoVistoAgendaExportado>($"""
            SELECT v.ItemAgendaId, i.Titulo, v.Dia, v.VistoEm
            FROM usuarios.OcorrenciasVistasAgendaPessoal v
            JOIN usuarios.ItensAgendaPessoal i ON i.ItemAgendaId = v.ItemAgendaId
            WHERE i.UsuarioId = {usuario}
            ORDER BY v.VistoEm DESC, v.ItemAgendaId, v.Dia
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
    }

    private async Task<IReadOnlyList<HistoriaExportada>> HistoriasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<HistoriaExportada>($"""
            SELECT h.HistoriaId, h.VidaId, h.Titulo, h.Conteudo,
                CONVERT(datetime2, h.DataAcontecimento) AS DataAcontecimento, h.Visibilidade, h.DataCriacao, h.DataAlteracao
            FROM vidas.Historias h
            JOIN vidas.Vidas v ON v.VidaId = h.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = h.VidaId AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1
            WHERE h.CriadoPorUsuarioId = {usuario} AND h.StatusHistoria = 1
                AND (h.AlteradoPorUsuarioId IS NULL OR h.AlteradoPorUsuarioId = {usuario})
            ORDER BY h.DataCriacao DESC, h.HistoriaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<MemoriaExportada>> MemoriasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<MemoriaExportada>($"""
            SELECT m.MemoriaId, m.VidaId, m.Titulo, m.Conteudo, m.Importancia,
                m.Origem, m.Visibilidade, m.DataCriacao, m.DataAlteracao
            FROM memorias.Memorias m
            JOIN vidas.Vidas v ON v.VidaId = m.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = m.VidaId AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1
            WHERE m.CriadoPorUsuarioId = {usuario} AND m.StatusMemoria = 1
                AND (m.AlteradoPorUsuarioId IS NULL OR m.AlteradoPorUsuarioId = {usuario})
            ORDER BY m.DataCriacao DESC, m.MemoriaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<MensagemExportada>> ConversasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<MensagemExportada>($"""
            SELECT m.MensagemId, c.ConversaId, c.VidaId, m.NumeroSequencial, m.Conteudo, m.DataCriacao
            FROM ia.Mensagens m JOIN ia.Conversas c ON c.ConversaId = m.ConversaId
            JOIN vidas.Vidas v ON v.VidaId = c.VidaId AND v.StatusVida = 1
            WHERE m.UsuarioAutorId = {usuario} AND m.Papel = 2 AND m.StatusMensagem = 1
                AND c.IniciadaPorUsuarioId = {usuario} AND c.StatusConversa IN (1,2)
                AND EXISTS (SELECT 1 FROM vidas.Participantes p WHERE p.VidaId = v.VidaId
                    AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1)
            ORDER BY m.DataCriacao DESC, m.MensagemId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<RegistroSuporteExportado>> SuporteAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<RegistroSuporteExportado>($"""
            SELECT c.ChamadoId, CAST(NULL AS uniqueidentifier) AS MensagemId, c.NumeroProtocolo, c.Assunto,
                'ABERTURA' AS Tipo, c.DescricaoInicial AS Conteudo, c.DataCriacao
            FROM suporte.Chamados c WHERE c.UsuarioSolicitanteId = {usuario}
            UNION ALL
            SELECT c.ChamadoId, m.MensagemChamadoId, c.NumeroProtocolo, c.Assunto, m.TipoAutor, m.Mensagem, m.DataCriacao
            FROM suporte.Chamados c JOIN suporte.MensagensChamado m ON m.ChamadoId = c.ChamadoId
            WHERE c.UsuarioSolicitanteId = {usuario} AND m.NotaInterna = 0
            ORDER BY DataCriacao DESC, ChamadoId, MensagemId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<ArquivoExportado>> ArquivosAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<ArquivoExportado>($"""
            SELECT ArquivoId, NomeOriginal, ContentType, TamanhoBytes, StatusArquivo, DataUpload
            FROM armazenamento.Arquivos
            WHERE UsuarioProprietarioId = {usuario} AND CriadoPorUsuarioId = {usuario}
                AND StatusArquivo IN ('ATIVO','NA_LIXEIRA')
            ORDER BY DataUpload DESC, ArquivoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
}
