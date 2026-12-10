using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    private sealed record AnexoParaLixeira(string StatusArquivo, Guid UsuarioProprietarioId, long TamanhoBytes,
        long? ItemLixeiraId, DateTime? DataLimiteRestauracao);

    public async Task<IReadOnlyList<AnexoHistoriaLixeira>?> ListarAnexosLixeiraAsync(Guid usuario, Guid vida, Guid historia,
        int pagina, CancellationToken ct)
    {
        var permitido = Visiveis(usuario, vida).Where(h => h.HistoriaId == historia &&
            Seguranca.Participantes(usuario, vida).Any(p => p.Papel != PapelParticipanteVidaEnum.Leitor));
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<AnexoHistoriaLixeira>($"""
            SELECT a.ArquivoId, a.NomeOriginal, a.TamanhoBytes, l.DataExclusao, l.DataLimiteRestauracao
            FROM armazenamento.Lixeira l JOIN armazenamento.Arquivos a ON a.ArquivoId = l.ArquivoId
            JOIN armazenamento.VinculosArquivos v ON v.ArquivoId = a.ArquivoId
            WHERE v.VidaId = {vida} AND v.RegistroId = {historia} AND v.TipoRegistro = 'HISTORIA'
                AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL AND a.ProvedorArmazenamento = 'SQL_SERVER'
                AND a.StatusArquivo = 'NA_LIXEIRA' AND l.StatusItem = 'NA_LIXEIRA'
                AND l.DataLimiteRestauracao > SYSUTCDATETIME()
            """).Where(a => permitido.Any()).OrderByDescending(a => a.DataExclusao).ThenBy(a => a.ArquivoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<ResultadoAnexoHistoria> AlterarLixeiraAnexoAsync(Guid usuario, Guid vida, Guid historia,
        Guid arquivo, int? diasRecuperacao, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Visiveis(usuario, vida).AnyAsync(h => h.HistoriaId == historia, ct))
            return ResultadoAnexoHistoria.NaoEncontrado;
        if (!await Seguranca.Participantes(usuario, vida).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct))
            return ResultadoAnexoHistoria.Proibido;

        var anexo = await db.Database.SqlQuery<AnexoParaLixeira>($"""
            SELECT a.StatusArquivo, a.UsuarioProprietarioId, a.TamanhoBytes, l.ItemLixeiraId, l.DataLimiteRestauracao
            FROM armazenamento.Arquivos a WITH (UPDLOCK,HOLDLOCK)
            JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            LEFT JOIN armazenamento.Lixeira l ON l.ArquivoId = a.ArquivoId AND l.StatusItem = 'NA_LIXEIRA'
            WHERE a.ArquivoId = {arquivo} AND a.ProvedorArmazenamento = 'SQL_SERVER'
                AND a.StatusArquivo IN ('ATIVO','NA_LIXEIRA')
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v WHERE v.ArquivoId = a.ArquivoId
                    AND v.VidaId = {vida} AND v.RegistroId = {historia} AND v.TipoRegistro = 'HISTORIA'
                    AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL)
                AND 1 = (SELECT COUNT(*) FROM armazenamento.VinculosArquivos v
                    WHERE v.ArquivoId = a.ArquivoId AND v.DataDesvinculo IS NULL)
            """).SingleOrDefaultAsync(ct);
        if (anexo is null)
            return ResultadoAnexoHistoria.NaoEncontrado;

        var agora = DateTime.UtcNow;
        if (diasRecuperacao is int dias)
        {
            if (anexo.StatusArquivo == "NA_LIXEIRA")
                return ResultadoAnexoHistoria.Sucesso;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.Arquivos SET StatusArquivo = 'NA_LIXEIRA' WHERE ArquivoId = {arquivo};

                INSERT armazenamento.Lixeira (ArquivoId, UsuarioId, ExcluidoPorUsuarioId, DataExclusao, DataLimiteRestauracao)
                VALUES ({arquivo}, {anexo.UsuarioProprietarioId}, {usuario}, {agora}, {agora.AddDays(dias)});
                """, ct);
        }
        else
        {
            if (anexo.StatusArquivo == "ATIVO")
                return ResultadoAnexoHistoria.Sucesso;
            if (anexo.ItemLixeiraId is null)
                return ResultadoAnexoHistoria.Conflito;
            if (anexo.DataLimiteRestauracao <= agora)
                return ResultadoAnexoHistoria.PrazoExpirado;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.Arquivos SET StatusArquivo = 'ATIVO' WHERE ArquivoId = {arquivo};
                UPDATE armazenamento.Lixeira SET StatusItem = 'RESTAURADO', DataRestauracao = {agora}
                WHERE ItemLixeiraId = {anexo.ItemLixeiraId};
                """, ct);
        }

        var tipo = diasRecuperacao.HasValue ? "EXCLUSAO" : "RESTAURACAO";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, TipoMovimentacao, QuantidadeBytes, ExecutadoPorUsuarioId)
            VALUES ({anexo.UsuarioProprietarioId}, {arquivo}, {tipo}, {anexo.TamanhoBytes}, {usuario});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoAnexoHistoria.Sucesso;
    }
}
