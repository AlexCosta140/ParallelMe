using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Repositories.Armazenamento;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    private sealed record CapaRegistrada(Guid HistoriaId, string TipoMime, byte[]? Conteudo, Guid? ChaveNuvem, byte[]? HashNuvem);

    public async Task<ConteudoCapaVida?> ObterCapaVidaAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        var capa = await db.Database.SqlQuery<CapaRegistrada>($"""
            SELECT v.HistoriaId, m.TipoMime, c.Conteudo, c.ChaveNuvem, c.HashNuvem
            FROM vidas.CapasVida v
            JOIN armazenamento.Arquivos a ON a.ArquivoId = v.ArquivoId
            JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            CROSS APPLY armazenamento.ClassificarMidia(COALESCE(SUBSTRING(c.Conteudo, 1, 16), c.PrefixoMidia)) m
            WHERE v.VidaId = {vida} AND a.StatusArquivo = 'ATIVO' AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos x WHERE x.ArquivoId = v.ArquivoId
                    AND x.VidaId = v.VidaId AND x.RegistroId = v.HistoriaId AND x.TipoRegistro = 'HISTORIA'
                    AND x.Finalidade IN ('ANEXO','CAPA') AND x.DataDesvinculo IS NULL)
            """).Where(c => Visiveis(usuario, vida).Any(h => h.HistoriaId == c.HistoriaId && h.Visibilidade == Compartilhada))
            .SingleOrDefaultAsync(ct);
        if (capa is null || !ImagemCapaValida(capa.TipoMime))
            return null;

        return new(capa.TipoMime,
            await ConteudoHibrido.LerAsync(capa.Conteudo, capa.ChaveNuvem, capa.HashNuvem, objetos, ct));
    }

    public async Task<ResultadoCapaVida> AlterarCapaVidaAsync(Guid usuario, Guid vida, OrigemCapaVida? origem,
        byte[] versaoRegistro, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct))
            return ResultadoCapaVida.NaoEncontrada;
        var registro = await Seguranca.BloquearVida(vida, ct);
        if (registro is null || registro.StatusVida != StatusVidaEnum.Ativa)
            return ResultadoCapaVida.NaoEncontrada;
        var papel = await Seguranca.Participantes(usuario, vida).Select(p => (PapelParticipanteVidaEnum?)p.Papel).SingleOrDefaultAsync(ct);
        if (papel is null)
            return ResultadoCapaVida.NaoEncontrada;
        if (papel != PapelParticipanteVidaEnum.Proprietario)
            return ResultadoCapaVida.Proibida;
        if (!registro.VersaoRegistro.AsSpan().SequenceEqual(versaoRegistro))
            return ResultadoCapaVida.VersaoDesatualizada;

        if (origem is not null)
        {
            if (!await Visiveis(usuario, vida).AnyAsync(h => h.HistoriaId == origem.HistoriaId && h.Visibilidade == Compartilhada, ct))
                return ResultadoCapaVida.NaoEncontrada;
            var midia = await ObterMidiaAsync(usuario, vida, origem.HistoriaId, origem.ArquivoId, ct);
            if (midia is null)
                return ResultadoCapaVida.NaoEncontrada;
            if (!ImagemCapaValida(midia.TipoMime))
                return ResultadoCapaVida.ImagemInvalida;
        }

        var atual = await db.Database.SqlQuery<OrigemCapaVida>($"""
            SELECT HistoriaId, ArquivoId FROM vidas.CapasVida WHERE VidaId = {vida}
            """).SingleOrDefaultAsync(ct);
        var url = origem is null ? null : $"/api/vidas/{vida:D}/capa";
        if (atual == origem && registro.ImagemCapaUrl == url)
            return ResultadoCapaVida.Sucesso;

        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE vidas.CapasVida WHERE VidaId = {vida}", ct);
        if (origem is not null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.CapasVida (VidaId, HistoriaId, ArquivoId) VALUES ({vida}, {origem.HistoriaId}, {origem.ArquivoId})
                """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE vidas.Vidas SET ImagemCapaUrl = {url}, DataAlteracao = SYSUTCDATETIME() WHERE VidaId = {vida}
            """, ct);

        await tx.CommitAsync(ct);
        return ResultadoCapaVida.Sucesso;
    }

    private static bool ImagemCapaValida(string mime)
        => FormatosMidiaHistoria.Reconhecidos.Any(f => f.TipoMime == mime && f.Categoria == "imagem");
}
