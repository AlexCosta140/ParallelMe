using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Privacidade.StatusPolitica;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class AceitesPoliticas(ParallelMeDbContext db) : IAceitesPoliticas
{
    private const int TamanhoPagina = 30;

    public async Task<IReadOnlyList<PoliticaParaAceite>> PendentesAsync(Guid usuario, int pagina, CancellationToken ct)
    {
        var itens = await PoliticaPrivacidadeRepository.Vigentes(db, DateTime.UtcNow)
            .Where(p => !db.AceitesPoliticas.Any(a => a.UsuarioId == usuario &&
                a.PoliticaPrivacidadeId == p.PoliticaPrivacidadeId))
            .OrderByDescending(p => p.Obrigatoria).ThenBy(p => p.TipoPolitica).ThenBy(p => p.Codigo)
            .ThenBy(p => p.PoliticaPrivacidadeId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        return itens.Select(p => new PoliticaParaAceite(p.PoliticaPrivacidadeId, p.TipoPolitica, p.Codigo,
            p.Versao, p.Titulo, p.Conteudo, p.URLPublica, p.Obrigatoria, HashPublicado(p))).ToArray();
    }

    public async Task<IReadOnlyList<AceiteRegistrado>> HistoricoAsync(Guid usuario, int pagina, CancellationToken ct)
        => await (from a in db.AceitesPoliticas.AsNoTracking()
                  join p in db.PoliticasPrivacidade.AsNoTracking() on a.PoliticaPrivacidadeId equals p.PoliticaPrivacidadeId
                  where a.UsuarioId == usuario
                  orderby a.DataResposta descending, a.AceitePoliticaId
                  select new AceiteRegistrado(p.PoliticaPrivacidadeId, p.TipoPolitica, p.Codigo,
                      p.Versao, p.Titulo, a.Aceito, a.DataResposta, a.TextoApresentadoHash))
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<StatusPolitica> AceitarAsync(Guid usuario, Guid id, AceitarPolitica dados, CancellationToken ct)
    {
        if (dados.ConteudoHash.Length != 32)
            return Invalido;

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = {usuario} AND StatusConta = 2 AND EmailConfirmado = 1
            """).AnyAsync(ct))
            return NaoEncontrado;

        var existente = await db.AceitesPoliticas.AsNoTracking().SingleOrDefaultAsync(a =>
            a.UsuarioId == usuario && a.PoliticaPrivacidadeId == id, ct);
        if (existente is not null)
            return existente.Aceito && HashIgual(existente.TextoApresentadoHash, dados.ConteudoHash) ? Sucesso : Conflito;

        var atual = await PoliticaPrivacidadeRepository.Vigentes(db, DateTime.UtcNow)
            .SingleOrDefaultAsync(p => p.PoliticaPrivacidadeId == id, ct);
        if (atual is null)
            return NaoEncontrado;

        var hash = HashPublicado(atual);
        if (!HashIgual(hash, dados.ConteudoHash))
            return Conflito;

        var aceite = AceitePolitica.Registrar(usuario, id, true, "CONFIGURACAO", dados.VersaoAplicativo?.Trim(), hash, null);
        db.AceitesPoliticas.Add(aceite);
        await db.SaveChangesAsync(ct);

        if (atual.Obrigatoria && atual.TipoPolitica == "TERMOS_USO")
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE usuarios.Usuarios SET VersaoTermosAceita = {atual.Versao}, DataAceiteTermos = {aceite.DataResposta}
                WHERE UsuarioId = {usuario}
                """, ct);
        if (atual.Obrigatoria && atual.TipoPolitica == "PRIVACIDADE")
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE usuarios.Usuarios SET VersaoPrivacidadeAceita = {atual.Versao}, DataAceitePrivacidade = {aceite.DataResposta}
                WHERE UsuarioId = {usuario}
                """, ct);

        await tx.CommitAsync(ct);
        return Sucesso;
    }

    private static bool HashIgual(byte[]? anterior, byte[] atual)
        => anterior is { Length: 32 } && CryptographicOperations.FixedTimeEquals(anterior, atual);

    private static byte[] HashPublicado(PoliticaPrivacidade politica)
    {
        var hash = GestaoPoliticas.HashTexto(politica.Conteudo);
        if (politica.ConteudoHash is { } armazenado && !HashIgual(armazenado, hash))
            throw new InvalidOperationException("O hash armazenado não corresponde ao conteúdo da política.");

        return hash;
    }
}
