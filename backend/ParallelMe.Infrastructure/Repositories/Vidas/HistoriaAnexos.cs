using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    private const int LimiteConteudoAnexo = 10 * 1024 * 1024;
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
            SELECT a.ArquivoId, a.NomeOriginal, a.TamanhoBytes, a.DataUpload
            FROM armazenamento.Arquivos a JOIN armazenamento.VinculosArquivos v ON v.ArquivoId = a.ArquivoId
            JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            WHERE v.VidaId = {vida} AND v.RegistroId = {historia}
                AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL
                AND a.StatusArquivo = 'ATIVO' AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
            """).Where(a => visiveis.Any()).OrderByDescending(a => a.DataUpload).ThenBy(a => a.ArquivoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<ConteudoAnexoHistoria?> BaixarAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo, CancellationToken ct)
        => db.Database.SqlQuery<ConteudoAnexoHistoria>($"""
            SELECT a.NomeOriginal, c.Conteudo
            FROM armazenamento.Arquivos a JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            WHERE a.ArquivoId = {arquivo} AND a.StatusArquivo = 'ATIVO'
                AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v
                    WHERE v.ArquivoId = a.ArquivoId AND v.VidaId = {vida} AND v.RegistroId = {historia}
                        AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL)
            """).Where(a => Visiveis(usuario, vida).Any(h => h.HistoriaId == historia)).SingleOrDefaultAsync(ct);

    public async Task<ResultadoAnexoHistoria> EnviarAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo,
        string nome, byte[] conteudo, CancellationToken ct)
    {
        nome = Path.GetFileName(nome.Replace('\\', '/')).Trim();
        if (arquivo == Guid.Empty || nome.Length is 0 or > 260 || nome is "." or ".." || nome.Any(char.IsControl) ||
            conteudo.Length is 0 or > LimiteConteudoAnexo)
            return ResultadoAnexoHistoria.ArquivoInvalido;

        var hash = SHA256.HashData(conteudo);
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Visiveis(usuario, vida).AnyAsync(h => h.HistoriaId == historia, ct))
            return ResultadoAnexoHistoria.NaoEncontrado;

        if (!await Seguranca.Participantes(usuario, vida).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct))
            return ResultadoAnexoHistoria.Proibido;

        var enviada = await db.Database.SqlQuery<ArquivoEnviado>($"""
            SELECT a.NomeOriginal, a.HashConteudo FROM armazenamento.Arquivos a
            WHERE a.ArquivoId = {arquivo} AND a.CriadoPorUsuarioId = {usuario}
                AND a.StatusArquivo = 'ATIVO' AND a.ProvedorArmazenamento = 'SQL_SERVER' AND a.HashConteudo IS NOT NULL
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v
                    WHERE v.ArquivoId = a.ArquivoId AND v.VidaId = {vida} AND v.RegistroId = {historia}
                        AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL)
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
                VALUES ({arquivo}, {titular}, {nome}, {chave}, 'application/octet-stream', {conteudo.LongLength}, {hash},
                    'SQL_SERVER', {chave}, 'ATIVO', 'INDEFINIDO', {usuario});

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
