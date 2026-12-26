using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed partial class GeracaoConversas
{
    private sealed record CotaAnexoConversa(long CicloArmazenamentoId, long CotaPlanoBytes,
        long CotaAdicionalBytes, long EspacoUtilizadoBytes, long EspacoReservadoBytes);

    private async Task<bool> GravarAnexoAsync(GeracaoPendente geracao, byte[] conteudo,
        string mime, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var usuario = geracao.UsuarioId;
        var ciclos = await db.Database.SqlQuery<CotaAnexoConversa>($"""
            SELECT CicloArmazenamentoId, CotaPlanoBytes, CotaAdicionalBytes, EspacoUtilizadoBytes, EspacoReservadoBytes
            FROM armazenamento.CiclosArmazenamento WITH (UPDLOCK, HOLDLOCK)
            WHERE UsuarioId = {usuario} AND StatusCiclo = 'ATIVO'
              AND InicioCiclo <= {agora} AND FimCiclo > {agora}
            """).Take(2).ToListAsync(ct);
        if (ciclos.Count != 1) return false;
        var ciclo = ciclos[0];
        var disponivel = (decimal)ciclo.CotaPlanoBytes + ciclo.CotaAdicionalBytes -
            ciclo.EspacoUtilizadoBytes - ciclo.EspacoReservadoBytes;
        if (disponivel < conteudo.LongLength ||
            ciclo.EspacoUtilizadoBytes > long.MaxValue - conteudo.LongLength)
            return false;

        var arquivo = Guid.NewGuid();
        var chave = arquivo.ToString("N");
        var nome = mime switch
        {
            "image/png" => "anexo.png",
            "image/jpeg" => "anexo.jpg",
            _ => "anexo.pdf"
        };
        var hash = SHA256.HashData(conteudo);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT armazenamento.Arquivos (ArquivoId, UsuarioProprietarioId, NomeOriginal, NomeArmazenado,
                ContentType, TamanhoBytes, HashConteudo, ProvedorArmazenamento, ChaveObjeto, StatusArquivo,
                StatusVerificacao, CriadoPorUsuarioId)
            VALUES ({arquivo}, {usuario}, {nome}, {chave}, {mime}, {conteudo.LongLength}, {hash},
                'SQL_SERVER', {chave}, 'ATIVO', 'INDEFINIDO', {usuario});

            INSERT armazenamento.ConteudosArquivos (ArquivoId, Conteudo) VALUES ({arquivo}, {conteudo});
            INSERT ia.AnexosMensagem (MensagemId, ArquivoId)
            SELECT MensagemId, {arquivo} FROM ia.Mensagens WHERE ConversaId = {geracao.ConversaId}
                AND CodigoOperacao = {geracao.OperacaoId} AND Papel = 2 AND UsuarioAutorId = {usuario};
            IF @@ROWCOUNT <> 1 THROW 51020, N'Mensagem do anexo indisponível.', 1;

            UPDATE armazenamento.CiclosArmazenamento
                SET EspacoUtilizadoBytes = EspacoUtilizadoBytes + {conteudo.LongLength}
                WHERE CicloArmazenamentoId = {ciclo.CicloArmazenamentoId};
            INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, IdentificadorOperacao,
                TipoMovimentacao, QuantidadeBytes, ExecutadoPorUsuarioId)
            VALUES ({usuario}, {arquivo}, {arquivo}, 'UPLOAD', {conteudo.LongLength}, {usuario});
            """, ct);
        return true;
    }
}
