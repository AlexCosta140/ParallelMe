using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Repositories.Armazenamento;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    private sealed record VinculoCapa(long VinculoArquivoId, byte[] Assinatura);

    public async Task<CapaHistoria?> ObterCapaAsync(Guid usuario, Guid vida, Guid historia, CancellationToken ct)
    {
        var item = await db.Database.SqlQuery<ConteudoHistoriaHibrido>($"""
            SELECT a.NomeOriginal, c.Conteudo, c.ChaveNuvem, c.HashNuvem
            FROM armazenamento.VinculosArquivos v
            JOIN armazenamento.Arquivos a ON a.ArquivoId = v.ArquivoId
            JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            WHERE v.VidaId = {vida} AND v.RegistroId = {historia} AND v.TipoRegistro = 'HISTORIA'
                AND v.Finalidade = 'CAPA' AND v.DataDesvinculo IS NULL
                AND a.StatusArquivo = 'ATIVO' AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
            """).Where(c => Visiveis(usuario, vida).Any(h => h.HistoriaId == historia)).SingleOrDefaultAsync(ct);

        if (item is null)
            return null;
        var bytes = await ConteudoHibrido.LerAsync(item.Conteudo, item.ChaveNuvem, item.HashNuvem, objetos, ct);
        return TipoImagem(bytes) is string tipo ? new(bytes, tipo) : null;
    }

    public async Task<ResultadoAnexoHistoria> DefinirCapaAsync(Guid usuario, Guid vida, Guid historia, Guid? arquivo,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var acesso = await AutorizarEdicaoAnexoAsync(usuario, vida, historia, ct);
        if (acesso != ResultadoAnexoHistoria.Sucesso)
            return acesso;

        long? vinculo = null;
        if (arquivo.HasValue)
        {
            var candidato = await db.Database.SqlQuery<VinculoCapa>($"""
                SELECT v.VinculoArquivoId, COALESCE(SUBSTRING(c.Conteudo, 1, 16), c.PrefixoMidia) AS Assinatura
                FROM armazenamento.VinculosArquivos v
                JOIN armazenamento.Arquivos a ON a.ArquivoId = v.ArquivoId
                JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
                WHERE v.ArquivoId = {arquivo} AND v.VidaId = {vida} AND v.RegistroId = {historia}
                    AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade IN ('ANEXO','CAPA') AND v.DataDesvinculo IS NULL
                    AND a.StatusArquivo = 'ATIVO' AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
                """).OrderBy(v => v.VinculoArquivoId).FirstOrDefaultAsync(ct);

            if (candidato is null)
                return ResultadoAnexoHistoria.NaoEncontrado;
            if (TipoImagem(candidato.Assinatura) is null)
                return ResultadoAnexoHistoria.ArquivoInvalido;
            vinculo = candidato.VinculoArquivoId;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE armazenamento.VinculosArquivos SET Finalidade = 'ANEXO'
            WHERE VidaId = {vida} AND RegistroId = {historia} AND TipoRegistro = 'HISTORIA'
                AND Finalidade = 'CAPA' AND DataDesvinculo IS NULL;

            UPDATE armazenamento.VinculosArquivos SET Finalidade = 'CAPA'
            WHERE VinculoArquivoId = {vinculo};
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoAnexoHistoria.Sucesso;
    }

    private async Task<ResultadoAnexoHistoria> AutorizarEdicaoAnexoAsync(Guid usuario, Guid vida, Guid historia,
        CancellationToken ct)
    {
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Visiveis(usuario, vida).AnyAsync(h => h.HistoriaId == historia, ct))
            return ResultadoAnexoHistoria.NaoEncontrado;

        return await Seguranca.Participantes(usuario, vida).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct)
            ? ResultadoAnexoHistoria.Sucesso : ResultadoAnexoHistoria.Proibido;
    }

    private static string? TipoImagem(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) &&
            bytes.Length >= 16 && bytes[12..16].SequenceEqual("IHDR"u8))
            return "image/png";
        if (bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            return "image/jpeg";
        if (bytes.Length >= 16 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8) &&
            (bytes[12..16].SequenceEqual("VP8 "u8) || bytes[12..16].SequenceEqual("VP8L"u8) ||
                bytes[12..16].SequenceEqual("VP8X"u8)))
            return "image/webp";
        return null;
    }
}
