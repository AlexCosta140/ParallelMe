using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ParallelMe.Infrastructure.Data;

namespace apiParallelMe.Services;

public sealed class ProntidaoBanco(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var banco = scope.ServiceProvider.GetRequiredService<ParallelMeDbContext>();
        var compativel = await banco.Database.SqlQueryRaw<int>("""
            SELECT CASE WHEN COL_LENGTH(N'pagamentos.Transacoes', N'AlteracaoPlanoId') IS NOT NULL
                AND COL_LENGTH(N'assinaturas.AlteracoesAgendadas', N'CanalWeb') IS NOT NULL
                AND OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.ExpurgosVidaObjetos', N'U') IS NOT NULL
                AND OBJECT_ID(N'armazenamento.ComprasEspacoWeb', N'U') IS NOT NULL
                AND OBJECT_ID(N'assinaturas.ComprasVagasWeb', N'U') IS NOT NULL
                AND OBJECT_ID(N'pagamentos.SituacaoConciliacoesAdicionais', N'V') IS NOT NULL
                AND OBJECT_ID(N'suporte.FilaAtendimento', N'V') IS NOT NULL
                AND OBJECT_ID(N'suporte.AvaliacoesChamado', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.ComentariosConteudo', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.ModeracaoComentariosConteudo', N'U') IS NOT NULL
                AND COL_LENGTH(N'ia.ConversaCompartilhamentos', N'VersaoPublico') IS NOT NULL
                AND OBJECT_ID(N'ia.ConversaCompartilhamentosRecebidosArquivados', N'U') IS NOT NULL
                AND OBJECT_ID(N'ia.HistoricoPublicoCompartilhamento', N'U') IS NOT NULL
                AND OBJECT_ID(N'notificacoes.PreferenciasCanal', N'IF') IS NOT NULL
                AND OBJECT_ID(N'notificacoes.HistoricoPreferenciasUsuario', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.CapasVida', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.MembrosChatVidaAtuais', N'V') IS NOT NULL
                AND OBJECT_ID(N'vidas.MensagensChatVida', N'U') IS NOT NULL
                AND OBJECT_ID(N'assinaturas.UpgradesWeb', N'U') IS NOT NULL
                AND OBJECT_ID(N'ia.SugestoesVida', N'U') IS NOT NULL
                AND OBJECT_ID(N'ia.PersonalidadeEfetiva', N'IF') IS NOT NULL
                AND COL_LENGTH(N'ia.ConfiguracoesPersonalidade', N'EstiloPersonalizado') IS NOT NULL
                AND COL_LENGTH(N'ia.ConfiguracoesPersonalidadeEscopo', N'EstiloPersonalizado') IS NOT NULL
                AND OBJECT_ID(N'suporte.PrazosChamados', N'V') IS NOT NULL
                AND OBJECT_ID(N'admin.IncidentesPublicos', N'U') IS NOT NULL
                AND OBJECT_ID(N'admin.AtualizacoesIncidente', N'U') IS NOT NULL
                AND OBJECT_ID(N'usuarios.EtapasMissao', N'U') IS NOT NULL
                AND OBJECT_ID(N'suporte.Etiquetas', N'U') IS NOT NULL
                AND OBJECT_ID(N'suporte.EtiquetasChamado', N'U') IS NOT NULL
                AND OBJECT_ID(N'suporte.ModelosResposta', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.RevisoesBifurcacao', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.RevisoesAlternativa', N'U') IS NOT NULL
                AND OBJECT_ID(N'admin.EstadoPublicoComponentes', N'V') IS NOT NULL
                AND OBJECT_ID(N'ia.AvataresPrivados', N'U') IS NOT NULL
                AND OBJECT_ID(N'assinaturas.SelecaoAdicionaisRenovacao', N'U') IS NOT NULL
                AND OBJECT_ID(N'assinaturas.AdicionaisPagosRenovacao', N'U') IS NOT NULL
                AND OBJECT_ID(N'assinaturas.ProdutosLojas', N'U') IS NOT NULL
                AND OBJECT_ID(N'assinaturas.VinculosAppStore', N'U') IS NOT NULL
                AND OBJECT_ID(N'pagamentos.ReferenciasSimuladas', N'SO') IS NOT NULL
                AND OBJECT_ID(N'vidas.ConteudosColecionaveis', N'V') IS NOT NULL
                AND COL_LENGTH(N'suporte.Categorias', N'VersaoRegistro') IS NOT NULL
                AND OBJECT_ID(N'suporte.HistoricoPrioridades', N'U') IS NOT NULL
                AND OBJECT_ID(N'suporte.ChamadosAcompanhados', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.ItensLinhaTempo', N'V') IS NOT NULL
                AND OBJECT_ID(N'vidas.ConteudosLixeira', N'V') IS NOT NULL
                AND OBJECT_ID(N'usuarios.LembretesMissoes', N'U') IS NOT NULL
                AND OBJECT_ID(N'vidas.OrigensAlternativa', N'U') IS NOT NULL
                AND OBJECT_ID(N'ia.AnexosMensagem', N'U') IS NOT NULL
                THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync(cancellationToken);
        return compativel == 1 ? HealthCheckResult.Healthy() :
            HealthCheckResult.Unhealthy("Esquema do banco incompatível com esta versão.");
    }
}
