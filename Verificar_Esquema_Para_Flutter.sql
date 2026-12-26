-- Diagnóstico de homologação. Executar conectado como a conta SQL usada pela API.
-- As verificações abaixo correspondem ao endpoint /health/ready.
SET NOCOUNT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test')
    THROW 51000, N'Selecione o banco de homologação do ParallelMe.', 1;

DECLARE @Requisitos TABLE (
    Objeto sysname NOT NULL,
    TipoObjeto nvarchar(2) NULL,
    Coluna sysname NULL
);

INSERT INTO @Requisitos (Objeto, TipoObjeto, Coluna)
VALUES
    (N'pagamentos.Transacoes', NULL, N'AlteracaoPlanoId'),
    (N'assinaturas.AlteracoesAgendadas', NULL, N'CanalWeb'),
    (N'vidas.ExpurgosVida', N'U', NULL),
    (N'vidas.ExpurgosVidaObjetos', N'U', NULL),
    (N'armazenamento.ComprasEspacoWeb', N'U', NULL),
    (N'assinaturas.ComprasVagasWeb', N'U', NULL),
    (N'pagamentos.SituacaoConciliacoesAdicionais', N'V', NULL),
    (N'suporte.FilaAtendimento', N'V', NULL),
    (N'suporte.AvaliacoesChamado', N'U', NULL),
    (N'vidas.ComentariosConteudo', N'U', NULL),
    (N'vidas.ModeracaoComentariosConteudo', N'U', NULL),
    (N'ia.ConversaCompartilhamentos', NULL, N'VersaoPublico'),
    (N'ia.ConversaCompartilhamentosRecebidosArquivados', N'U', NULL),
    (N'ia.HistoricoPublicoCompartilhamento', N'U', NULL),
    (N'notificacoes.PreferenciasCanal', N'IF', NULL),
    (N'notificacoes.HistoricoPreferenciasUsuario', N'U', NULL),
    (N'vidas.CapasVida', N'U', NULL),
    (N'vidas.MembrosChatVidaAtuais', N'V', NULL),
    (N'vidas.MensagensChatVida', N'U', NULL),
    (N'assinaturas.UpgradesWeb', N'U', NULL),
    (N'ia.SugestoesVida', N'U', NULL),
    (N'ia.PersonalidadeEfetiva', N'IF', NULL),
    (N'ia.ConfiguracoesPersonalidade', NULL, N'EstiloPersonalizado'),
    (N'ia.ConfiguracoesPersonalidadeEscopo', NULL, N'EstiloPersonalizado'),
    (N'suporte.PrazosChamados', N'V', NULL),
    (N'admin.IncidentesPublicos', N'U', NULL),
    (N'admin.AtualizacoesIncidente', N'U', NULL),
    (N'usuarios.EtapasMissao', N'U', NULL),
    (N'suporte.Etiquetas', N'U', NULL),
    (N'suporte.EtiquetasChamado', N'U', NULL),
    (N'suporte.ModelosResposta', N'U', NULL),
    (N'vidas.RevisoesBifurcacao', N'U', NULL),
    (N'vidas.RevisoesAlternativa', N'U', NULL),
    (N'admin.EstadoPublicoComponentes', N'V', NULL),
    (N'ia.AvataresPrivados', N'U', NULL),
    (N'assinaturas.SelecaoAdicionaisRenovacao', N'U', NULL),
    (N'assinaturas.AdicionaisPagosRenovacao', N'U', NULL),
    (N'assinaturas.ProdutosLojas', N'U', NULL),
    (N'assinaturas.VinculosAppStore', N'U', NULL),
    (N'pagamentos.ReferenciasSimuladas', N'SO', NULL),
    (N'vidas.ConteudosColecionaveis', N'V', NULL),
    (N'suporte.Categorias', NULL, N'VersaoRegistro'),
    (N'suporte.HistoricoPrioridades', N'U', NULL),
    (N'suporte.ChamadosAcompanhados', N'U', NULL),
    (N'vidas.ItensLinhaTempo', N'V', NULL),
    (N'vidas.ConteudosLixeira', N'V', NULL),
    (N'usuarios.LembretesMissoes', N'U', NULL),
    (N'vidas.OrigensAlternativa', N'U', NULL),
    (N'ia.AnexosMensagem', N'U', NULL);

SELECT r.Objeto, r.TipoObjeto, r.Coluna
FROM @Requisitos AS r
WHERE (r.Coluna IS NULL AND OBJECT_ID(r.Objeto, r.TipoObjeto) IS NULL)
   OR (r.Coluna IS NOT NULL AND COL_LENGTH(r.Objeto, r.Coluna) IS NULL)
ORDER BY r.Objeto, r.Coluna;

IF @@ROWCOUNT <> 0
    THROW 51001, N'Objetos ou colunas ausentes ou sem visibilidade para a conta da API.', 1;

PRINT N'Os requisitos do endpoint de prontidão estão disponíveis.';
