using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed class ExtratoArmazenamento(ParallelMeDbContext db) : IExtratoArmazenamento
{
    private const int TamanhoPagina = 30;

    private IQueryable<CicloArmazenamento> Ciclos(Guid usuario) => db.Database.SqlQuery<CicloArmazenamento>($"""
        SELECT CicloArmazenamentoId AS CicloId, InicioCiclo AS Inicio, FimCiclo AS Fim, StatusCiclo AS Status,
            CotaPlanoBytes, CotaAdicionalBytes, EspacoUtilizadoBytes AS UtilizadosBytes, EspacoReservadoBytes AS ReservadosBytes
        FROM armazenamento.CiclosArmazenamento WHERE UsuarioId = {usuario}
        """);

    private IQueryable<MovimentoArmazenamento> Movimentos(Guid usuario) => db.Database.SqlQuery<MovimentoArmazenamento>($"""
        SELECT MovimentacaoEspacoId AS MovimentoId, TipoMovimentacao AS Tipo,
            QuantidadeBytes, DataMovimentacao AS Data
        FROM armazenamento.MovimentacoesEspaco WHERE UsuarioId = {usuario}
        """);

    public async Task<IReadOnlyList<CicloArmazenamento>> CiclosAsync(Guid usuario, int pagina, CancellationToken ct)
        => await Ciclos(usuario).OrderByDescending(c => c.Inicio).ThenByDescending(c => c.CicloId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<CicloArmazenamento?> CicloAsync(Guid usuario, long id, CancellationToken ct)
        => Ciclos(usuario).SingleOrDefaultAsync(c => c.CicloId == id, ct);

    public async Task<IReadOnlyList<MovimentoArmazenamento>> MovimentosAsync(Guid usuario, DateTime? inicio,
        DateTime? fim, int pagina, CancellationToken ct)
        => await Movimentos(usuario).Where(m => (inicio == null || m.Data >= inicio) && (fim == null || m.Data < fim))
            .OrderByDescending(m => m.Data).ThenByDescending(m => m.MovimentoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<MovimentoArmazenamento?> MovimentoAsync(Guid usuario, long id, CancellationToken ct)
        => Movimentos(usuario).SingleOrDefaultAsync(m => m.MovimentoId == id, ct);

    public async Task<IReadOnlyList<ConsumoPorMidia>> ConsumoPorMidiaAsync(Guid usuario, CancellationToken ct)
        => await db.Database.SqlQuery<ConsumoPorMidia>($"""
            SELECT t.Categoria,
                SUM(CONVERT(bigint, CASE WHEN a.StatusArquivo = 'ATIVO' THEN 1 ELSE 0 END)) AS ArquivosAtivos,
                SUM(CONVERT(decimal(28,0), CASE WHEN a.StatusArquivo = 'ATIVO' THEN a.TamanhoBytes ELSE 0 END)) AS BytesAtivos,
                SUM(CONVERT(bigint, CASE WHEN a.StatusArquivo = 'NA_LIXEIRA' THEN 1 ELSE 0 END)) AS ArquivosNaLixeira,
                SUM(CONVERT(decimal(28,0), CASE WHEN a.StatusArquivo = 'NA_LIXEIRA' THEN a.TamanhoBytes ELSE 0 END)) AS BytesNaLixeira
            FROM armazenamento.Arquivos a
            LEFT JOIN armazenamento.ConteudosArquivos c ON a.ArquivoId = c.ArquivoId
                AND a.ContentType = 'application/octet-stream'
            CROSS APPLY armazenamento.ClassificarMidia(COALESCE(SUBSTRING(c.Conteudo, 1, 16), c.PrefixoMidia)) midia
            CROSS APPLY (VALUES (CASE WHEN c.ArquivoId IS NOT NULL THEN midia.TipoMime ELSE a.ContentType END)) mime(Tipo)
            CROSS APPLY (VALUES (CASE
                WHEN mime.Tipo LIKE 'image/%' THEN 'imagem'
                WHEN mime.Tipo LIKE 'video/%' THEN 'video'
                WHEN mime.Tipo LIKE 'audio/%' THEN 'audio'
                WHEN mime.Tipo = 'application/pdf' THEN 'documento'
                ELSE 'outro' END)) t(Categoria)
            WHERE a.UsuarioProprietarioId = {usuario} AND a.StatusArquivo IN ('ATIVO','NA_LIXEIRA')
            GROUP BY t.Categoria ORDER BY t.Categoria
            """).ToListAsync(ct);

    public async Task<IReadOnlyList<AlertaCotaArmazenamento>> AlertasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<AlertaCotaArmazenamento>($"""
            SELECT n.NotificacaoId, f.Percentual, n.DataCriacao AS Data, n.Lida, n.Arquivada
            FROM notificacoes.Notificacoes n
            JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId
            JOIN (VALUES ('ARMAZENAMENTO_70',70),('ARMAZENAMENTO_85',85),
                ('ARMAZENAMENTO_95',95),('ARMAZENAMENTO_100',100)) f(Codigo, Percentual) ON f.Codigo = t.Codigo
            WHERE n.UsuarioId = {usuario} AND n.EntidadeTipo = 'ARMAZENAMENTO'
            ORDER BY n.DataCriacao DESC, n.NotificacaoId OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
}
