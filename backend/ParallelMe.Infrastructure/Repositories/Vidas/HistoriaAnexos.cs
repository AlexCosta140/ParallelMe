using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Repositories.Armazenamento;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    private sealed record ArquivoEnviado(string NomeOriginal, byte[] HashConteudo);
    private sealed record CotaAnexo(long CicloArmazenamentoId, long CotaPlanoBytes, long CotaAdicionalBytes,
        long EspacoUtilizadoBytes, long EspacoReservadoBytes);

    public async Task<IReadOnlyList<AnexoHistoria>?> ListarAnexosAsync(Guid usuario, Guid vida, Guid historia, int pagina,
        CancellationToken ct)
    {
        var visiveis = Visiveis(usuario, vida).Where(h => h.HistoriaId == historia);
        if (!await visiveis.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<AnexoHistoria>($"""
            SELECT a.ArquivoId, a.NomeOriginal, a.TamanhoBytes, a.DataUpload,
                CAST(CASE WHEN v.Finalidade = 'CAPA' THEN 1 ELSE 0 END AS bit) AS Capa
            FROM armazenamento.Arquivos a JOIN armazenamento.VinculosArquivos v ON v.ArquivoId = a.ArquivoId
            JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            WHERE v.VidaId = {vida} AND v.RegistroId = {historia}
                AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade IN ('ANEXO','CAPA') AND v.DataDesvinculo IS NULL
                AND a.StatusArquivo = 'ATIVO' AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
            """).Where(a => visiveis.Any()).OrderByDescending(a => a.DataUpload).ThenBy(a => a.ArquivoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<ConteudoAnexoHistoria?> BaixarAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo, CancellationToken ct)
    {
        var item = await db.Database.SqlQuery<ConteudoHistoriaHibrido>($"""
            SELECT a.NomeOriginal, c.Conteudo, c.ChaveNuvem, c.HashNuvem
            FROM armazenamento.Arquivos a JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            WHERE a.ArquivoId = {arquivo} AND a.StatusArquivo = 'ATIVO'
                AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v
                    WHERE v.ArquivoId = a.ArquivoId AND v.VidaId = {vida} AND v.RegistroId = {historia}
                        AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade IN ('ANEXO','CAPA') AND v.DataDesvinculo IS NULL)
            """).Where(a => Visiveis(usuario, vida).Any(h => h.HistoriaId == historia)).SingleOrDefaultAsync(ct);

        return item is null ? null : new(item.NomeOriginal,
            await ConteudoHibrido.LerAsync(item.Conteudo, item.ChaveNuvem, item.HashNuvem, objetos, ct));
    }

    private sealed record ConteudoHistoriaHibrido(string NomeOriginal, byte[]? Conteudo, Guid? ChaveNuvem, byte[]? HashNuvem);

    public async Task<ResultadoAnexoHistoria> EnviarAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo,
        string nome, byte[] conteudo, CancellationToken ct)
    {
        nome = Path.GetFileName(nome.Replace('\\', '/')).Trim();
        if (arquivo == Guid.Empty || nome.Length is 0 or > 260 || nome is "." or ".." || nome.Any(char.IsControl) ||
            conteudo.Length is 0 or > FormatosMidiaHistoria.LimiteBytes)
            return ResultadoAnexoHistoria.ArquivoInvalido;

        var hash = SHA256.HashData(conteudo);
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var acesso = await AutorizarEdicaoAnexoAsync(usuario, vida, historia, ct);
        if (acesso != ResultadoAnexoHistoria.Sucesso)
            return acesso;

        var enviada = await db.Database.SqlQuery<ArquivoEnviado>($"""
            SELECT a.NomeOriginal, a.HashConteudo FROM armazenamento.Arquivos a
            WHERE a.ArquivoId = {arquivo} AND a.CriadoPorUsuarioId = {usuario}
                AND a.StatusArquivo = 'ATIVO' AND a.ProvedorArmazenamento = 'SQL_SERVER' AND a.HashConteudo IS NOT NULL
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v
                    WHERE v.ArquivoId = a.ArquivoId AND v.VidaId = {vida} AND v.RegistroId = {historia}
                        AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade IN ('ANEXO','CAPA') AND v.DataDesvinculo IS NULL)
            """).SingleOrDefaultAsync(ct);
        if (enviada is not null)
            return enviada.NomeOriginal == nome && enviada.HashConteudo.AsSpan().SequenceEqual(hash)
                ? ResultadoAnexoHistoria.Sucesso : ResultadoAnexoHistoria.Conflito;

        var titular = await db.ParticipantesVida.AsNoTracking()
            .Where(p => p.VidaId == vida && p.Papel == PapelParticipanteVidaEnum.Proprietario &&
                p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo)
            .Select(p => (Guid?)p.UsuarioId).SingleOrDefaultAsync(ct);
        if (titular is null)
            return ResultadoAnexoHistoria.NaoEncontrado;
        var agora = DateTime.UtcNow;
        var ciclos = await db.Database.SqlQuery<CotaAnexo>($"""
            SELECT CicloArmazenamentoId, CotaPlanoBytes, CotaAdicionalBytes, EspacoUtilizadoBytes, EspacoReservadoBytes
            FROM armazenamento.CiclosArmazenamento WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = {titular} AND StatusCiclo = 'ATIVO' AND InicioCiclo <= {agora} AND FimCiclo > {agora}
            """).Take(2).ToListAsync(ct);
        if (ciclos.Count != 1)
            return ResultadoAnexoHistoria.CotaInsuficiente;
        var ciclo = ciclos[0];
        var disponivel = (decimal)ciclo.CotaPlanoBytes + ciclo.CotaAdicionalBytes -
            ciclo.EspacoUtilizadoBytes - ciclo.EspacoReservadoBytes;
        if (disponivel < conteudo.Length || ciclo.EspacoUtilizadoBytes > long.MaxValue - conteudo.Length)
            return ResultadoAnexoHistoria.CotaInsuficiente;

        try
        {
            var chave = arquivo.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT armazenamento.Arquivos (ArquivoId, UsuarioProprietarioId, NomeOriginal, NomeArmazenado,
                    ContentType, TamanhoBytes, HashConteudo, ProvedorArmazenamento, ChaveObjeto,
                    StatusArquivo, StatusVerificacao, CriadoPorUsuarioId)
                SELECT {arquivo}, {titular}, {nome}, {chave}, m.TipoMime, {conteudo.LongLength}, {hash},
                    'SQL_SERVER', {chave}, 'ATIVO', 'INDEFINIDO', {usuario}
                FROM armazenamento.ClassificarMidia({conteudo[..Math.Min(conteudo.Length, 16)]}) m;

                INSERT armazenamento.ConteudosArquivos (ArquivoId, Conteudo) VALUES ({arquivo}, {conteudo});
                INSERT armazenamento.VinculosArquivos (ArquivoId, VidaId, TipoRegistro, RegistroId, Finalidade, VinculadoPorUsuarioId)
                VALUES ({arquivo}, {vida}, 'HISTORIA', {historia}, 'ANEXO', {usuario});

                UPDATE armazenamento.CiclosArmazenamento SET EspacoUtilizadoBytes = EspacoUtilizadoBytes + {conteudo.LongLength}
                WHERE CicloArmazenamentoId = {ciclo.CicloArmazenamentoId};
                INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, IdentificadorOperacao, TipoMovimentacao,
                    QuantidadeBytes, ExecutadoPorUsuarioId)
                VALUES ({titular}, {arquivo}, {arquivo}, 'UPLOAD', {conteudo.LongLength}, {usuario});
                """, ct);
            await tx.CommitAsync(ct);
            return ResultadoAnexoHistoria.Sucesso;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return ResultadoAnexoHistoria.Conflito;
        }
    }
}
