using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida
{
    private IQueryable<PastaConversa> Pastas(Guid usuario, Guid vida) =>
        db.Database.SqlQuery<PastaConversa>($"""
            SELECT PastaId, Nome FROM ia.PastasConversas
            WHERE UsuarioId = {usuario} AND VidaId = {vida}
            """).Where(p => Seguranca.VidasAcessiveis(usuario, vida).Any());

    public async Task<IReadOnlyList<PastaConversa>?> ListarPastasAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;

        return await Pastas(usuario, vida).OrderBy(p => p.Nome).ThenBy(p => p.PastaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<(OperacaoConversa Resultado, Guid Id)> GravarPastaAsync(Guid usuario, Guid vida,
        Guid? pasta, string nome, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) || !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return (OperacaoConversa.NaoEncontrada, Guid.Empty);
        if (pasta is Guid atual && !await Pastas(usuario, vida).AnyAsync(p => p.PastaId == atual, ct))
            return (OperacaoConversa.NaoEncontrada, Guid.Empty);

        nome = nome.Trim();
        if (await Pastas(usuario, vida).AnyAsync(p => p.Nome == nome && p.PastaId != pasta, ct))
            return (OperacaoConversa.NomePastaEmUso, Guid.Empty);

        var id = pasta ?? Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF {pasta} IS NULL
                INSERT ia.PastasConversas (PastaId, VidaId, UsuarioId, Nome)
                VALUES ({id}, {vida}, {usuario}, {nome});
            ELSE
                UPDATE ia.PastasConversas SET Nome = {nome}
                WHERE PastaId = {id} AND VidaId = {vida} AND UsuarioId = {usuario};
            """, ct);
        await tx.CommitAsync(ct);
        return (OperacaoConversa.Sucesso, id);
    }

    public async Task<OperacaoConversa> ExcluirPastaAsync(Guid usuario, Guid vida, Guid pasta, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) || !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return OperacaoConversa.NaoEncontrada;

        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM ia.PastasConversas WHERE PastaId = {pasta} AND VidaId = {vida} AND UsuarioId = {usuario}
            """, ct);
        await tx.CommitAsync(ct);
        return linhas > 0 ? OperacaoConversa.Sucesso : OperacaoConversa.NaoEncontrada;
    }

    public async Task<OperacaoConversa> MoverParaPastaAsync(Guid usuario, Guid vida, Guid conversa, Guid? compartilhamento,
        Guid? pasta, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) || !await Conversas(usuario, vida)
            .AnyAsync(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento, ct))
            return OperacaoConversa.NaoEncontrada;
        if (pasta is Guid id && !await Pastas(usuario, vida).AnyAsync(p => p.PastaId == id, ct))
            return OperacaoConversa.NaoEncontrada;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM ia.ConversasEmPastas
            WHERE UsuarioId = {usuario} AND ConversaId = {conversa}
                AND (CompartilhamentoId = {compartilhamento} OR
                    (CompartilhamentoId IS NULL AND {compartilhamento} IS NULL));

            IF {pasta} IS NOT NULL
                INSERT ia.ConversasEmPastas (PastaId, UsuarioId, ConversaId, CompartilhamentoId)
                VALUES ({pasta}, {usuario}, {conversa}, {compartilhamento});
            """, ct);
        await tx.CommitAsync(ct);
        return OperacaoConversa.Sucesso;
    }
}
