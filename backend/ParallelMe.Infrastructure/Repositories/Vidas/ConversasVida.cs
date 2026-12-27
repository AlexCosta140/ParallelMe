using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida(ParallelMeDbContext db) : IConversasVida, IExportacaoConversa
{
    private const int TamanhoPagina = 30;
    private SegurancaVida Seguranca => new(db);

    private IQueryable<ConversaAcessivel> Conversas(Guid usuario, Guid vida) =>
        db.Database.SqlQuery<ConversaAcessivel>($"""
            SELECT c.ConversaId, c.CompartilhamentoId, c.Titulo, c.IniciadaPorUsuarioId, c.Modo, c.StatusConversa, c.DataReferencia,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM ia.ConversaFavoritos f
                    WHERE f.UsuarioId = {usuario} AND f.ConversaId = c.ConversaId
                        AND (f.CompartilhamentoId = c.CompartilhamentoId OR
                            (f.CompartilhamentoId IS NULL AND c.CompartilhamentoId IS NULL))
                ) THEN 1 ELSE 0 END AS bit) AS Favorita, organizacao.PastaId, original.TituloSugerido,
                CASE WHEN c.Modo = 2 THEN compartilhamento.CategoriaSnapshotId ELSE fonte.CategoriaHistoriaId END AS CategoriaId
            FROM ia.ConversasAcessiveis({usuario}, {vida}) c
            JOIN ia.Conversas fonte ON fonte.ConversaId = c.ConversaId
            LEFT JOIN ia.ConversaCompartilhamentos compartilhamento ON compartilhamento.CompartilhamentoId = c.CompartilhamentoId
            LEFT JOIN ia.Conversas original ON original.ConversaId = c.ConversaId
                AND c.CompartilhamentoId IS NULL AND original.IniciadaPorUsuarioId = {usuario}
            LEFT JOIN ia.ConversasEmPastas organizacao ON organizacao.UsuarioId = {usuario}
                AND organizacao.ConversaId = c.ConversaId AND (organizacao.CompartilhamentoId = c.CompartilhamentoId OR
                    (organizacao.CompartilhamentoId IS NULL AND c.CompartilhamentoId IS NULL))
            """).Where(c => Seguranca.VidasAcessiveis(usuario, vida).Any());

    public async Task<IReadOnlyList<ConversaAcessivel>?> ListarAsync(Guid usuario, Guid vida, int pagina,
        CancellationToken ct, bool somenteFavoritas = false, Guid? pasta = null, bool? arquivadas = null)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;

        if (pasta is Guid id && !await Pastas(usuario, vida).AnyAsync(p => p.PastaId == id, ct))
            return null;

        var consultas = Conversas(usuario, vida)
            .Where(c => (!somenteFavoritas || c.Favorita) && (pasta == null || c.PastaId == pasta));
        if (arquivadas is bool filtroArquivo)
            consultas = consultas.Where(c => (c.StatusConversa == 2) == filtroArquivo);

        return await consultas.OrderByDescending(c => c.DataReferencia)
            .ThenBy(c => c.ConversaId).ThenBy(c => c.CompartilhamentoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MensagemConversa>?> MensagensAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, int pagina, CancellationToken ct, bool maisRecentes = false, long? antesDe = null)
    {
        var fontes = Conversas(usuario, vida).Where(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento);
        if (!await fontes.AnyAsync(ct))
            return null;

        var visiveis = MensagensVisiveis(fontes, conversa, compartilhamento);
        if (antesDe is long limite)
            return await visiveis.Where(m => m.NumeroSequencial < limite)
                .OrderByDescending(m => m.NumeroSequencial).Take(TamanhoPagina).ToListAsync(ct);

        var ordenadas = maisRecentes
            ? visiveis.OrderByDescending(m => m.NumeroSequencial)
            : visiveis.OrderBy(m => m.NumeroSequencial);
        return await ordenadas.Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AnexoConversaItem>?> ListarAnexosAsync(Guid usuario, Guid vida, Guid conversa,
        string? formato, string? nome, int pagina, CancellationToken ct)
    {
        var propria = Conversas(usuario, vida).Where(c => c.ConversaId == conversa &&
            c.CompartilhamentoId == null && c.IniciadaPorUsuarioId == usuario);
        if (!await propria.AnyAsync(ct)) return null;

        return await db.Database.SqlQuery<AnexoConversaItem>($"""
            SELECT m.MensagemId, a.NomeOriginal AS Nome, a.ContentType AS TipoMime,
                a.TamanhoBytes, m.NumeroSequencial, m.DataCriacao
            FROM ia.AnexosMensagem x
            JOIN ia.Mensagens m ON m.MensagemId = x.MensagemId
            JOIN armazenamento.Arquivos a ON a.ArquivoId = x.ArquivoId
            WHERE m.ConversaId = {conversa} AND m.Papel = 2
                AND m.UsuarioAutorId = {usuario} AND m.StatusMensagem = 1
                AND a.StatusArquivo = 'ATIVO'
            """).Where(a => propria.Any() &&
                (formato == null || (formato == "pdf" && a.TipoMime == "application/pdf") ||
                 (formato == "imagem" && (a.TipoMime == "image/png" || a.TipoMime == "image/jpeg"))))
            .Where(a => nome == null || a.Nome.Contains(nome))
            .OrderByDescending(a => a.NumeroSequencial)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<AnexoConversaDownload?> BaixarAnexoAsync(Guid usuario, Guid vida, Guid conversa,
        Guid mensagem, CancellationToken ct)
    {
        var propria = Conversas(usuario, vida).Where(c => c.ConversaId == conversa &&
            c.CompartilhamentoId == null && c.IniciadaPorUsuarioId == usuario);
        return await db.Database.SqlQuery<AnexoConversaDownload>($"""
            SELECT a.NomeOriginal AS Nome, d.Conteudo
            FROM ia.AnexosMensagem x
            JOIN ia.Mensagens m ON m.MensagemId = x.MensagemId
            JOIN armazenamento.Arquivos a ON a.ArquivoId = x.ArquivoId
            JOIN armazenamento.ConteudosArquivos d ON d.ArquivoId = a.ArquivoId
            WHERE m.MensagemId = {mensagem} AND m.ConversaId = {conversa}
                AND m.Papel = 2 AND m.UsuarioAutorId = {usuario} AND m.StatusMensagem = 1
                AND a.StatusArquivo = 'ATIVO'
            """).Where(_ => propria.Any()).SingleOrDefaultAsync(ct);
    }

    private IQueryable<MensagemConversa> MensagensVisiveis(IQueryable<ConversaAcessivel> fontes, Guid conversa,
        Guid? compartilhamento)
    {
        var mensagens = db.Database.SqlQuery<MensagemConversa>($"""
            SELECT m.MensagemId, m.NumeroSequencial, m.Papel, m.Conteudo, m.DataCriacao, m.RespostaOriginalId,
                CASE WHEN {compartilhamento} IS NULL THEN a.NomeOriginal END AS AnexoNome
            FROM ia.Mensagens m
            LEFT JOIN ia.AnexosMensagem x ON x.MensagemId = m.MensagemId
            LEFT JOIN armazenamento.Arquivos a ON a.ArquivoId = x.ArquivoId AND a.StatusArquivo = 'ATIVO'
            WHERE m.ConversaId = {conversa} AND m.Papel IN (2,3) AND m.StatusMensagem = 1
            """).Where(m => fontes.Any(c => c.Modo != 2));
        var copias = db.Database.SqlQuery<MensagemConversa>($"""
            SELECT m.MensagemOriginalId AS MensagemId, m.NumeroSequencial, m.Papel,
                   m.ConteudoSnapshot AS Conteudo, m.DataMensagemOriginal AS DataCriacao, m.RespostaOriginalId, CAST(NULL AS nvarchar(260)) AS AnexoNome
            FROM ia.ConversaCompartilhamentoMensagens m
            WHERE m.CompartilhamentoId = {compartilhamento} AND m.Papel IN (2,3)
            """).Where(m => fontes.Any(c => c.Modo == 2));
        return mensagens.Concat(copias);
    }

    private async Task<bool> BloquearVidaAsync(Guid usuario, Guid vida, CancellationToken ct)
        => await Seguranca.BloquearUsuario(usuario, ct) &&
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida == StatusVidaEnum.Ativa;

    public async Task<(OperacaoConversa Resultado, Guid Id)> CriarAsync(Guid usuario, Guid vida, string? titulo,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearVidaAsync(usuario, vida, ct))
            return (OperacaoConversa.NaoEncontrada, Guid.Empty);

        var papel = await Seguranca.Participantes(usuario, vida).Select(p => (PapelParticipanteVidaEnum?)p.Papel)
            .SingleOrDefaultAsync(ct);
        if (papel is null)
            return (OperacaoConversa.NaoEncontrada, Guid.Empty);
        if (papel == PapelParticipanteVidaEnum.Leitor)
            return (OperacaoConversa.Proibida, Guid.Empty);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT ia.Conversas (ConversaId, VidaId, IniciadaPorUsuarioId, Titulo)
            VALUES ({id}, {vida}, {usuario}, {titulo?.Trim()});
            """, ct);
        await tx.CommitAsync(ct);
        return (OperacaoConversa.Sucesso, id);
    }

    public async Task<OperacaoConversa> EditarAsync(Guid usuario, Guid vida, Guid conversa, string? titulo,
        bool? arquivar, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) || !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return OperacaoConversa.NaoEncontrada;

        var status = arquivar == true ? (byte)2 : (byte)1;
        var qtd = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.Conversas
            SET Titulo = CASE WHEN {arquivar} IS NULL THEN {titulo?.Trim()} ELSE Titulo END,
                TituloSugerido = CASE WHEN {arquivar} IS NULL THEN NULL ELSE TituloSugerido END,
                StatusConversa = CASE WHEN {arquivar} IS NULL THEN StatusConversa ELSE {status} END,
                DataArquivamento = CASE WHEN {arquivar} IS NULL THEN DataArquivamento
                    WHEN {arquivar} = 1 THEN COALESCE(DataArquivamento, SYSUTCDATETIME()) ELSE NULL END
            WHERE ConversaId = {conversa} AND VidaId = {vida} AND IniciadaPorUsuarioId = {usuario}
                AND StatusConversa IN (1,2);
            """, ct);
        await tx.CommitAsync(ct);
        return qtd == 1 ? OperacaoConversa.Sucesso : OperacaoConversa.NaoEncontrada;
    }

    public async Task<(OperacaoConversa Resultado, Guid Id)> CompartilharAsync(Guid usuario, Guid vida,
        Guid conversa, CompartilharConversaRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearVidaAsync(usuario, vida, ct))
            return (OperacaoConversa.NaoEncontrada, Guid.Empty);

        var participantes = db.ParticipantesVida.AsNoTracking().Where(p => p.VidaId == vida &&
            p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo);
        var podeCompartilhar = await participantes.AnyAsync(p => p.UsuarioId == usuario &&
            p.Papel != PapelParticipanteVidaEnum.Leitor, ct);
        if (!podeCompartilhar || !await Conversas(usuario, vida).AnyAsync(c =>
            c.ConversaId == conversa && c.CompartilhamentoId == null, ct))
            return (OperacaoConversa.NaoEncontrada, Guid.Empty);

        var destinatarios = dados.Destinatarios;
        if (destinatarios.Contains(usuario) || destinatarios.Distinct().Count() != destinatarios.Length ||
            await participantes.CountAsync(p => destinatarios.Contains(p.UsuarioId), ct) != destinatarios.Length)
            return (OperacaoConversa.DestinatariosInvalidos, Guid.Empty);

        var id = Guid.NewGuid();
        var escopo = destinatarios.Length == 0 ? 1 : 2;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT ia.ConversaCompartilhamentos (CompartilhamentoId, ConversaId, CompartilhadoPorUsuarioId,
                TipoCompartilhamento, EscopoCompartilhamento, TituloSnapshot, CategoriaSnapshotId)
            SELECT {id}, ConversaId, {usuario}, {dados.Modo}, {escopo},
                CASE WHEN {dados.Modo} = 2 THEN Titulo END,
                CASE WHEN {dados.Modo} = 2 THEN CategoriaHistoriaId END
            FROM ia.Conversas WHERE ConversaId = {conversa};

            IF {dados.Modo} = 2
                INSERT ia.ConversaCompartilhamentoMensagens (CompartilhamentoId, MensagemOriginalId,
                    NumeroSequencial, Papel, ConteudoSnapshot, DataMensagemOriginal, RespostaOriginalId)
                SELECT {id}, MensagemId, NumeroSequencial, Papel, Conteudo, DataCriacao, RespostaOriginalId FROM ia.Mensagens
                WHERE ConversaId = {conversa} AND Papel IN (2,3) AND StatusMensagem = 1;
            """, ct);
        foreach (var destinatario in destinatarios)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.ConversaCompartilhamentoDestinatarios (CompartilhamentoId, UsuarioDestinatarioId)
                VALUES ({id}, {destinatario});
                """, ct);
        await tx.CommitAsync(ct);
        return (OperacaoConversa.Sucesso, id);
    }

    public async Task<OperacaoConversa> RevogarAsync(Guid usuario, Guid vida, Guid conversa, Guid compartilhamento,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) || !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return OperacaoConversa.NaoEncontrada;

        var qtd = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE s SET StatusCompartilhamento = 2, DataRevogacao = COALESCE(s.DataRevogacao, SYSUTCDATETIME())
            FROM ia.ConversaCompartilhamentos s JOIN ia.Conversas c ON c.ConversaId = s.ConversaId
            WHERE s.CompartilhamentoId = {compartilhamento} AND c.ConversaId = {conversa} AND c.VidaId = {vida}
                AND c.IniciadaPorUsuarioId = {usuario} AND s.CompartilhadoPorUsuarioId = {usuario};
            """, ct);
        await tx.CommitAsync(ct);
        return qtd == 1 ? OperacaoConversa.Sucesso : OperacaoConversa.NaoEncontrada;
    }

    public async Task<IReadOnlyList<ResultadoPesquisaVida>?> PesquisarAsync(Guid usuario, Guid vida, string termo,
        Guid? categoria, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct, string? tipo = null,
        byte? visibilidade = null)
    {
        var acesso = Seguranca.VidasAcessiveis(usuario, vida);
        if (!await acesso.AnyAsync(ct))
            return null;
        return await ResultadosPesquisa(usuario, vida, termo, categoria, de, ate, tipo, acesso, visibilidade)
            .OrderByDescending(r => r.DataReferencia).ThenBy(r => r.Tipo).ThenBy(r => r.Id)
            .ThenBy(r => r.CompartilhamentoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<ResumoPesquisaVida?> ResumirPesquisaAsync(Guid usuario, Guid vida, string termo, Guid? categoria,
        DateOnly? de, DateOnly? ate, CancellationToken ct, byte? visibilidade = null)
    {
        var acesso = Seguranca.VidasAcessiveis(usuario, vida);
        if (!await acesso.AnyAsync(ct))
            return null;
        var totais = await ResultadosPesquisa(usuario, vida, termo, categoria, de, ate, null, acesso, visibilidade)
            .GroupBy(r => r.Tipo).Select(r => new { Tipo = r.Key, Total = r.LongCount() })
            .ToDictionaryAsync(r => r.Tipo, r => r.Total, ct);
        return new(totais.GetValueOrDefault("historia"), totais.GetValueOrDefault("memoria"), totais.GetValueOrDefault("conversa"));
    }

    public async Task<PontoConversaPesquisa?> LocalizarNaConversaAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, string termo, CancellationToken ct)
    {
        var fontes = Conversas(usuario, vida)
            .Where(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento);
        var acessivel = await fontes.SingleOrDefaultAsync(ct);
        if (acessivel is null)
            return null;

        var ponto = await MensagensVisiveis(fontes, conversa, compartilhamento)
            .Where(m => m.Conteudo.Contains(termo))
            .OrderByDescending(m => m.NumeroSequencial)
            .Select(m => new { m.MensagemId, m.NumeroSequencial })
            .FirstOrDefaultAsync(ct);
        return new(acessivel, ponto?.MensagemId, ponto?.NumeroSequencial);
    }

    private IQueryable<ResultadoPesquisaVida> ResultadosPesquisa(Guid usuario, Guid vida, string termo, Guid? categoria,
        DateOnly? de, DateOnly? ate, string? tipo, IQueryable<Vida> acesso, byte? visibilidade)
    {
        DateTime? inicio = de?.ToDateTime(TimeOnly.MinValue);
        DateTime? fim = ate is DateOnly ultimo && ultimo < DateOnly.MaxValue ? ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue) : null;

        return db.Database.SqlQuery<ResultadoPesquisaVida>($"""
            SELECT h.HistoriaId AS Id, CAST(NULL AS uniqueidentifier) AS CompartilhamentoId,
                   'historia' AS Tipo, h.Titulo, h.CategoriaHistoriaId AS CategoriaId,
                   COALESCE(CAST(h.DataAcontecimento AS datetime2(3)), h.DataCriacao) AS DataReferencia
            FROM vidas.Historias h
            WHERE ({tipo} IS NULL OR {tipo} = 'historia') AND h.VidaId = {vida} AND h.StatusHistoria = 1 AND (h.Visibilidade = 1 OR h.CriadoPorUsuarioId = {usuario})
                AND ({visibilidade} IS NULL OR h.Visibilidade = {visibilidade})
                AND (CHARINDEX({termo}, h.Titulo) > 0 OR CHARINDEX({termo}, h.Conteudo) > 0)

            UNION ALL

            SELECT m.MemoriaId, NULL, 'memoria', m.Titulo, m.CategoriaId, m.DataCriacao
            FROM memorias.Memorias m
            WHERE ({tipo} IS NULL OR {tipo} = 'memoria') AND m.VidaId = {vida} AND m.StatusMemoria = 1 AND (m.Visibilidade = 1 OR m.CriadoPorUsuarioId = {usuario})
                AND ({visibilidade} IS NULL OR m.Visibilidade = {visibilidade})
                AND (CHARINDEX({termo}, m.Titulo) > 0 OR CHARINDEX({termo}, m.Conteudo) > 0)

            UNION ALL

            SELECT c.ConversaId, c.CompartilhamentoId, 'conversa', c.Titulo,
                CASE WHEN c.Modo = 2 THEN s.CategoriaSnapshotId ELSE fonte.CategoriaHistoriaId END, c.DataReferencia
            FROM ia.ConversasAcessiveis({usuario}, {vida}) c
            JOIN ia.Conversas fonte ON fonte.ConversaId = c.ConversaId
            LEFT JOIN ia.ConversaCompartilhamentos s ON s.CompartilhamentoId = c.CompartilhamentoId
            WHERE ({tipo} IS NULL OR {tipo} = 'conversa') AND ({visibilidade} IS NULL
                OR ({visibilidade} = 1 AND c.CompartilhamentoId IS NOT NULL)
                OR ({visibilidade} = 2 AND c.CompartilhamentoId IS NULL)) AND (CHARINDEX({termo}, c.Titulo) > 0
                OR (c.Modo <> 2 AND EXISTS (SELECT 1 FROM ia.Mensagens m
                    WHERE m.ConversaId = c.ConversaId AND m.Papel IN (2,3) AND m.StatusMensagem = 1
                        AND CHARINDEX({termo}, m.Conteudo) > 0))
                OR (c.Modo = 2 AND EXISTS (SELECT 1 FROM ia.ConversaCompartilhamentoMensagens m
                    WHERE m.CompartilhamentoId = c.CompartilhamentoId AND m.Papel IN (2,3)
                        AND CHARINDEX({termo}, m.ConteudoSnapshot) > 0)))
            """).Where(r => acesso.Any() && (categoria == null || r.CategoriaId == categoria) &&
                (inicio == null || r.DataReferencia >= inicio) && (fim == null || r.DataReferencia < fim));

    }
}
