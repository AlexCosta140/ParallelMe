:ON ERROR EXIT
SET NOCOUNT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test')
    THROW 51000, N'Selecione um banco de homologação do ParallelMe.', 1;
IF OBJECT_ID(N'notificacoes.PreferenciasCanal', N'IF') IS NULL
    THROW 51001, N'Aplique primeiro as atualizações até o script 099.', 1;
GO

PRINT N'Aplicando 100_Capa_Da_Vida.sql';
GO
:r database/100_Capa_Da_Vida.sql
GO

PRINT N'Aplicando 101_Chats_Da_Vida.sql';
GO
:r database/101_Chats_Da_Vida.sql
GO

PRINT N'Aplicando 102_Checkout_Upgrade_Web.sql';
GO
:r database/102_Checkout_Upgrade_Web.sql
GO

PRINT N'Aplicando 103_Sugestoes_Vida_IA.sql';
GO
:r database/103_Sugestoes_Vida_IA.sql
GO

PRINT N'Aplicando 104_Metas_Atendimento_Suporte.sql';
GO
:r database/104_Metas_Atendimento_Suporte.sql
GO

PRINT N'Aplicando 105_Incidentes_Publicos.sql';
GO
:r database/105_Incidentes_Publicos.sql
GO

PRINT N'Aplicando 106_Etapas_Missoes_Reais.sql';
GO
:r database/106_Etapas_Missoes_Reais.sql
GO

PRINT N'Aplicando 107_Organizacao_Atendimento.sql';
GO
:r database/107_Organizacao_Atendimento.sql
GO

PRINT N'Aplicando 108_Revisoes_Bifurcacoes.sql';
GO
:r database/108_Revisoes_Bifurcacoes.sql
GO

PRINT N'Aplicando 109_Componentes_Status.sql';
GO
:r database/109_Componentes_Status.sql
GO

PRINT N'Aplicando 110_Avatares_Privados.sql';
GO
:r database/110_Avatares_Privados.sql
GO

PRINT N'Aplicando 111_Selecao_Adicionais_Renovacao.sql';
GO
:r database/111_Selecao_Adicionais_Renovacao.sql
GO

PRINT N'Aplicando 112_Adicionais_Pagos_Renovacao.sql';
GO
:r database/112_Adicionais_Pagos_Renovacao.sql
GO

PRINT N'Aplicando 113_Catalogo_Lojas.sql';
GO
:r database/113_Catalogo_Lojas.sql
GO

PRINT N'Aplicando 114_Assinaturas_App_Store.sql';
GO
:r database/114_Assinaturas_App_Store.sql
GO

PRINT N'Aplicando 115_Pagamentos_Simulados.sql';
GO
:r database/115_Pagamentos_Simulados.sql
GO

PRINT N'Aplicando 116_Colecoes_Privadas_Vida.sql';
GO
:r database/116_Colecoes_Privadas_Vida.sql
GO

PRINT N'Aplicando 117_Categorias_Central_Ajuda.sql';
GO
:r database/117_Categorias_Central_Ajuda.sql
GO

PRINT N'Aplicando 118_Prioridade_Acompanhamento_Suporte.sql';
GO
:r database/118_Prioridade_Acompanhamento_Suporte.sql
GO

PRINT N'Aplicando 119_Linha_Tempo_Vida.sql';
GO
:r database/119_Linha_Tempo_Vida.sql
GO

PRINT N'Aplicando 120_Lixeira_Historias_Memorias.sql';
GO
:r database/120_Lixeira_Historias_Memorias.sql
GO

PRINT N'Aplicando 121_Lembretes_Missoes.sql';
GO
:r database/121_Lembretes_Missoes.sql
GO
