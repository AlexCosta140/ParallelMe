using System.Data;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Armazenamento;
using static ParallelMe.Application.Abstractions.Suporte.StatusAnexoChamado;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed class AnexosChamado(ParallelMeDbContext db, IObjetosPrivados? objetos = null) : IAnexosChamado
{
    private const int LimitePorContexto = 5;
    private const int TamanhoPagina = 30;
    private const string PermissaoAtender = "SUPORTE.ATENDER";

    private sealed record UploadExistente(Guid ChamadoId, Guid EnviadoPorUsuarioId, Guid? MensagemChamadoId,
        string NomeArquivo, string? HashSHA256, bool Excluido, string? ContextoEnvio);

    private sealed record AnexoHibrido(string NomeArquivo, byte[]? Conteudo, Guid? ChaveNuvem, byte[]? HashNuvem);

    private Task<bool> PodeAtenderAsync(Guid usuario, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({usuario}, {PermissaoAtender})
            """).AnyAsync(ct);

    public async Task<ResultadoAnexoChamado<IReadOnlyList<AnexoChamado>>> ListarAsync(Guid usuario, Guid chamado,
        AcessoAnexoChamado acesso, int pagina, CancellationToken ct, Guid? mensagemId = null)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var atendente = acesso == AcessoAnexoChamado.Atendente;
        if (atendente && !await PodeAtenderAsync(usuario, ct))
            return new(Proibido);
        if (!await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM suporte.Chamados
                WHERE ChamadoId = {chamado} AND ({atendente} = 1 OR UsuarioSolicitanteId = {usuario})
                """).AnyAsync(ct))
            return new(NaoEncontrado);

        if (mensagemId.HasValue && !await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM suporte.MensagensChamado
                WHERE MensagemChamadoId = {mensagemId} AND ChamadoId = {chamado}
                    AND ({atendente} = 1 OR NotaInterna = 0)
                """).AnyAsync(ct))
            return new(NaoEncontrado);

        var anexos = await db.Database.SqlQuery<AnexoChamado>($"""
            SELECT a.AnexoChamadoId, a.MensagemChamadoId, a.NomeArquivo, a.TamanhoBytes, a.DataEnvio,
                CONVERT(bit, COALESCE(m.NotaInterna, 0)) AS NotaInterna
            FROM suporte.AnexosChamado a
            JOIN suporte.ConteudosAnexosChamado b ON b.AnexoChamadoId = a.AnexoChamadoId
            LEFT JOIN suporte.MensagensChamado m ON m.MensagemChamadoId = a.MensagemChamadoId
                AND m.ChamadoId = a.ChamadoId
            WHERE a.ChamadoId = {chamado} AND a.Excluido = 0
                AND ({mensagemId} IS NULL OR a.MensagemChamadoId = {mensagemId})
                AND (a.MensagemChamadoId IS NULL OR (m.MensagemChamadoId IS NOT NULL
                    AND ({atendente} = 1 OR m.NotaInterna = 0)))
            ORDER BY a.DataEnvio, a.AnexoChamadoId OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, anexos);
    }

    public async Task<ResultadoAnexoChamado<ConteudoAnexoChamado>> BaixarAsync(Guid usuario, Guid chamado, Guid anexo,
        AcessoAnexoChamado acesso, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var atendente = acesso == AcessoAnexoChamado.Atendente;
        if (atendente && !await PodeAtenderAsync(usuario, ct))
            return new(Proibido);

        var arquivo = await db.Database.SqlQuery<AnexoHibrido>($"""
            SELECT a.NomeArquivo, b.Conteudo, b.ChaveNuvem, b.HashNuvem
            FROM suporte.AnexosChamado a
            JOIN suporte.ConteudosAnexosChamado b ON b.AnexoChamadoId = a.AnexoChamadoId
            JOIN suporte.Chamados c ON c.ChamadoId = a.ChamadoId
            LEFT JOIN suporte.MensagensChamado m ON m.MensagemChamadoId = a.MensagemChamadoId
                AND m.ChamadoId = a.ChamadoId
            WHERE a.AnexoChamadoId = {anexo} AND a.ChamadoId = {chamado} AND a.Excluido = 0
                AND ({atendente} = 1 OR c.UsuarioSolicitanteId = {usuario})
                AND (a.MensagemChamadoId IS NULL OR (m.MensagemChamadoId IS NOT NULL
                    AND ({atendente} = 1 OR m.NotaInterna = 0)))
            """).SingleOrDefaultAsync(ct);
        await tx.CommitAsync(ct);
        return arquivo is null ? new(NaoEncontrado) : new(Sucesso, new(arquivo.NomeArquivo,
            await ConteudoHibrido.LerAsync(arquivo.Conteudo, arquivo.ChaveNuvem, arquivo.HashNuvem, objetos, ct)));
    }

    public async Task<StatusAnexoChamado> EnviarAsync(Guid usuario, Guid chamado, Guid anexo, Guid? mensagem,
        AcessoAnexoChamado acesso, string nome, byte[] conteudo, CancellationToken ct)
    {
        nome = Path.GetFileName(nome.Replace('\\', '/')).Trim();
        if (anexo == Guid.Empty || mensagem == Guid.Empty || nome.Length is 0 or > 260 ||
            nome is "." or ".." || nome.Any(char.IsControl) || conteudo.Length is 0 or > IAnexosChamado.LimiteArquivo)
            return Invalido;

        var atendente = acesso == AcessoAnexoChamado.Atendente;
        var contexto = atendente ? "SUPORTE" : "USUARIO";
        var hash = Convert.ToHexString(SHA256.HashData(conteudo));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (atendente && !await PodeAtenderAsync(usuario, ct))
            return Proibido;

        try
        {
            var estado = await db.Database.SqlQuery<string>($"""
                SELECT s.Codigo AS [Value] FROM suporte.Chamados c WITH (UPDLOCK,HOLDLOCK)
                JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
                WHERE c.ChamadoId = {chamado} AND ({atendente} = 1 OR c.UsuarioSolicitanteId = {usuario})
                """).SingleOrDefaultAsync(ct);
            if (estado is null)
                return NaoEncontrado;

            if (mensagem.HasValue && !await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM suporte.MensagensChamado
                WHERE MensagemChamadoId = {mensagem} AND ChamadoId = {chamado} AND AutorUsuarioId = {usuario}
                    AND TipoAutor = {contexto} AND ({atendente} = 1 OR NotaInterna = 0)
                """).AnyAsync(ct))
                return NaoEncontrado;

            var anterior = await db.Database.SqlQuery<UploadExistente>($"""
                SELECT a.ChamadoId, a.EnviadoPorUsuarioId, a.MensagemChamadoId, a.NomeArquivo,
                    a.HashSHA256, a.Excluido, b.ContextoEnvio
                FROM suporte.AnexosChamado a WITH (UPDLOCK,HOLDLOCK)
                LEFT JOIN suporte.ConteudosAnexosChamado b ON b.AnexoChamadoId = a.AnexoChamadoId
                WHERE a.AnexoChamadoId = {anexo}
                """).SingleOrDefaultAsync(ct);
            if (anterior is not null)
                return anterior.ChamadoId == chamado && anterior.EnviadoPorUsuarioId == usuario &&
                    anterior.MensagemChamadoId == mensagem && anterior.ContextoEnvio == contexto && !anterior.Excluido &&
                    anterior.NomeArquivo == nome && anterior.HashSHA256 == hash ? Sucesso : Conflito;

            if (estado == "ENCERRADO" || (!atendente && estado == "RESOLVIDO"))
                return Finalizado;

            var quantidade = await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM suporte.AnexosChamado a
                JOIN suporte.ConteudosAnexosChamado b ON b.AnexoChamadoId = a.AnexoChamadoId
                WHERE a.ChamadoId = {chamado} AND b.ContextoEnvio = {contexto}
                """).SingleAsync(ct);
            if (quantidade >= LimitePorContexto)
                return Limite;

            var chave = anexo.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.AnexosChamado
                    (AnexoChamadoId, ChamadoId, MensagemChamadoId, EnviadoPorUsuarioId, NomeArquivo, NomeArmazenado,
                        ChaveArmazenamento, TipoMime, TamanhoBytes, HashSHA256)
                VALUES ({anexo}, {chamado}, {mensagem}, {usuario}, {nome}, {chave}, {chave},
                    'application/octet-stream', {conteudo.LongLength}, {hash});
                INSERT suporte.ConteudosAnexosChamado (AnexoChamadoId, Conteudo, ContextoEnvio)
                VALUES ({anexo}, {conteudo}, {contexto});
                INSERT suporte.HistoricoChamado (ChamadoId, UsuarioResponsavelId, TipoEvento, DadosAdicionaisJson)
                VALUES ({chamado}, {usuario}, 'ANEXO',
                    (SELECT {anexo} AS anexoChamadoId, {mensagem} AS mensagemChamadoId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER));
                """, ct);
            await tx.CommitAsync(ct);
            return Sucesso;
        }
        catch (SqlException ex) when (ex.Number is 1205 or 2601 or 2627)
        {
            return Conflito;
        }
    }
}
