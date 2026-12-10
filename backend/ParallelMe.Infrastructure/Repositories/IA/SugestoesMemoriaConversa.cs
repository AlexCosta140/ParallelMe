using Microsoft.EntityFrameworkCore;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed partial class GeracaoConversas
{
    private Task RegistrarSugestaoMemoriaAsync(GeracaoPendente resposta, string trecho, CancellationToken ct)
    {
        var sugestao = Guid.NewGuid();
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @fonte uniqueidentifier;
            SELECT @fonte = MensagemId FROM ia.Mensagens
            WHERE ConversaId = {resposta.ConversaId} AND CodigoOperacao = {resposta.OperacaoId}
                AND UsuarioAutorId = {resposta.UsuarioId} AND Papel = 2 AND StatusMensagem = 1;

            IF @fonte IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM memorias.SugestoesMemoria
                WHERE VidaId = {resposta.VidaId} AND UsuarioDestinatarioId = {resposta.UsuarioId}
                    AND CONVERT(varbinary(max), ConteudoSugerido) = CONVERT(varbinary(max), {trecho}))
            BEGIN
                INSERT memorias.SugestoesMemoria
                    (SugestaoMemoriaId, VidaId, UsuarioDestinatarioId, TituloSugerido, ConteudoSugerido, VisibilidadeSugerida)
                VALUES ({sugestao}, {resposta.VidaId}, {resposta.UsuarioId}, LEFT({trecho}, 80), {trecho}, 2);

                INSERT memorias.SugestaoMemoriaFontes (SugestaoMemoriaId, ConversaId, MensagemId, TrechoOrigem)
                VALUES ({sugestao}, {resposta.ConversaId}, @fonte, {trecho});
            END;
            """, ct);
    }
}
