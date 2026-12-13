using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class GestaoAcessoAdministrativo(ParallelMeDbContext db) : IGestaoAcessoAdministrativo
{
    public async Task<ResultadoGestaoAcesso> ExecutarAsync(Guid operador, AlteracaoAcesso alteracao, CancellationToken ct)
    {
        var acao = alteracao.Acao switch
        {
            AcaoGestaoAcesso.CriarPerfil => "CRIAR_PERFIL",
            AcaoGestaoAcesso.EditarPerfil => "EDITAR_PERFIL",
            AcaoGestaoAcesso.AtivarPerfil => "ATIVAR_PERFIL",
            AcaoGestaoAcesso.DesativarPerfil => "DESATIVAR_PERFIL",
            AcaoGestaoAcesso.ConcederPermissao => "CONCEDER_PERMISSAO",
            AcaoGestaoAcesso.RemoverPermissao => "REMOVER_PERMISSAO",
            AcaoGestaoAcesso.CadastrarAdministrador => "CADASTRAR_ADMINISTRADOR",
            AcaoGestaoAcesso.RevogarAdministrador => "REVOGAR_ADMINISTRADOR",
            AcaoGestaoAcesso.AtribuirPerfil => "ATRIBUIR_PERFIL",
            AcaoGestaoAcesso.RemoverPerfil => "REMOVER_PERFIL",
            _ => throw new ArgumentOutOfRangeException(nameof(alteracao))
        };

        try
        {
            var ids = await db.Database.SqlQuery<Guid>($"""
                DECLARE @Operador UNIQUEIDENTIFIER = {operador};
                DECLARE @Acao VARCHAR(40) = {acao};
                DECLARE @PerfilId UNIQUEIDENTIFIER = {alteracao.PerfilId};
                DECLARE @PermissaoId UNIQUEIDENTIFIER = {alteracao.PermissaoId};
                DECLARE @AdministradorId UNIQUEIDENTIFIER = {alteracao.AdministradorId};
                DECLARE @UsuarioId UNIQUEIDENTIFIER = {alteracao.UsuarioId};
                DECLARE @Codigo VARCHAR(60) = {alteracao.Codigo};
                DECLARE @Nome NVARCHAR(120) = {alteracao.Nome};
                DECLARE @Descricao NVARCHAR(500) = {alteracao.Descricao};

                SET NOCOUNT ON;
                SET XACT_ABORT ON;
                SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
                IF @@TRANCOUNT <> 0
                    THROW 51001, N'Execute fora de uma transação existente.', 1;

                DECLARE @GerirPerfis BIT = CASE WHEN @Acao IN (
                    'CRIAR_PERFIL', 'EDITAR_PERFIL', 'ATIVAR_PERFIL', 'DESATIVAR_PERFIL',
                    'CONCEDER_PERMISSAO', 'REMOVER_PERMISSAO') THEN 1 ELSE 0 END;
                IF @Acao IS NULL OR (@GerirPerfis = 0 AND @Acao NOT IN (
                    'CADASTRAR_ADMINISTRADOR', 'REVOGAR_ADMINISTRADOR', 'ATRIBUIR_PERFIL', 'REMOVER_PERFIL'))
                    THROW 51100, N'Operação inválida.', 1;

                DECLARE @PermissaoGestao VARCHAR(100) = CASE WHEN @GerirPerfis = 1
                    THEN 'SISTEMA.GERIR_PERFIS' ELSE 'SISTEMA.GERIR_ADMINISTRADORES' END;
                DECLARE @Entidade VARCHAR(150) = CASE WHEN @GerirPerfis = 1 THEN 'PerfilAcesso' ELSE 'Administrador' END;
                DECLARE @Id UNIQUEIDENTIFIER, @Anterior NVARCHAR(MAX), @Novo NVARCHAR(MAX),
                    @Lock INT, @OperadorId UNIQUEIDENTIFIER, @PerfilAtivo BIT, @PerfilSistema BIT,
                    @AdminAtivo BIT, @ContaAtiva BIT, @CodigoPermissao VARCHAR(100), @PermissaoAtiva BIT;
                DECLARE @PerfisRemovidos TABLE (PerfilId UNIQUEIDENTIFIER);

                BEGIN TRY
                    BEGIN TRANSACTION;
                    EXEC @Lock = sys.sp_getapplock @Resource = N'ParallelMe.GestaoAcessoAdministrativo',
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                    IF @Lock < 0
                        THROW 51104, N'A gestão de acesso está ocupada. Tente novamente.', 1;

                    SELECT @OperadorId = AdministradorId FROM admin.Administradores WHERE UsuarioId = @Operador;
                    IF NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@Operador, @PermissaoGestao))
                        OR NOT EXISTS (SELECT 1 FROM usuarios.Usuarios
                            WHERE UsuarioId = @Operador AND StatusConta = 2 AND EmailConfirmado = 1)
                        THROW 51101, N'Acesso administrativo insuficiente.', 1;

                    IF @GerirPerfis = 0
                    BEGIN
                        IF @Acao = 'CADASTRAR_ADMINISTRADOR'
                        BEGIN
                            SELECT @ContaAtiva = CASE WHEN StatusConta = 2 AND EmailConfirmado = 1 THEN 1 ELSE 0 END
                            FROM usuarios.Usuarios WHERE UsuarioId = @UsuarioId;
                            IF @ContaAtiva IS NULL
                                THROW 51102, N'Usuário não encontrado.', 1;
                            SELECT @AdministradorId = AdministradorId,
                                @AdminAtivo = CASE WHEN Ativo = 1 AND DataRevogacao IS NULL THEN 1 ELSE 0 END
                            FROM admin.Administradores WHERE UsuarioId = @UsuarioId;
                        END
                        ELSE
                        BEGIN
                            SELECT @UsuarioId = UsuarioId,
                                @AdminAtivo = CASE WHEN Ativo = 1 AND DataRevogacao IS NULL THEN 1 ELSE 0 END
                            FROM admin.Administradores WHERE AdministradorId = @AdministradorId;
                            IF @UsuarioId IS NULL
                                THROW 51102, N'Administrador não encontrado.', 1;
                        END;

                        IF @UsuarioId = @Operador OR EXISTS (
                            SELECT 1
                            FROM admin.AdministradorPerfis ap
                            JOIN admin.PerfisAcesso perfil ON perfil.PerfilAcessoId = ap.PerfilAcessoId
                            JOIN admin.PerfilPermissoes pp ON pp.PerfilAcessoId = perfil.PerfilAcessoId
                            JOIN admin.Permissoes p ON p.PermissaoId = pp.PermissaoId
                            WHERE ap.AdministradorId = @AdministradorId AND @AdminAtivo = 1
                                AND perfil.Ativo = 1 AND p.Ativa = 1
                                AND NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@Operador, p.Codigo)))
                            THROW 51101, N'Acesso administrativo insuficiente.', 1;

                        IF @Acao = 'CADASTRAR_ADMINISTRADOR' AND @ContaAtiva = 0
                            THROW 51103, N'A conta precisa estar ativa e com e-mail confirmado.', 1;
                        IF @Acao = 'ATRIBUIR_PERFIL' AND @AdminAtivo = 0
                            THROW 51103, N'O administrador precisa estar ativo.', 1;
                    END;

                    IF @Acao IN ('EDITAR_PERFIL', 'ATIVAR_PERFIL', 'DESATIVAR_PERFIL',
                        'CONCEDER_PERMISSAO', 'REMOVER_PERMISSAO', 'ATRIBUIR_PERFIL', 'REMOVER_PERFIL')
                    BEGIN
                        SELECT @PerfilAtivo = Ativo, @PerfilSistema = Sistema
                        FROM admin.PerfisAcesso WHERE PerfilAcessoId = @PerfilId;
                        IF @PerfilAtivo IS NULL
                            THROW 51102, N'Perfil não encontrado.', 1;
                        IF (@GerirPerfis = 1 AND (@PerfilSistema = 1 OR EXISTS (
                            SELECT 1 FROM admin.AdministradorPerfis
                            WHERE AdministradorId = @OperadorId AND PerfilAcessoId = @PerfilId)))
                            OR EXISTS (
                                SELECT 1 FROM admin.PerfilPermissoes pp
                                JOIN admin.Permissoes p ON p.PermissaoId = pp.PermissaoId
                                WHERE pp.PerfilAcessoId = @PerfilId AND p.Ativa = 1
                                    AND NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@Operador, p.Codigo)))
                            THROW 51101, N'Acesso administrativo insuficiente.', 1;
                        IF @Acao = 'ATRIBUIR_PERFIL' AND @PerfilAtivo = 0
                            THROW 51103, N'O perfil precisa estar ativo.', 1;
                    END;

                    IF @Acao IN ('CONCEDER_PERMISSAO', 'REMOVER_PERMISSAO')
                    BEGIN
                        SELECT @CodigoPermissao = Codigo, @PermissaoAtiva = Ativa
                        FROM admin.Permissoes WHERE PermissaoId = @PermissaoId;
                        IF @CodigoPermissao IS NULL
                            THROW 51102, N'Permissão não encontrada.', 1;
                        IF @Acao = 'CONCEDER_PERMISSAO'
                        BEGIN
                            IF @PermissaoAtiva = 0
                                THROW 51103, N'A permissão precisa estar ativa.', 1;
                            IF NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@Operador, @CodigoPermissao))
                                THROW 51101, N'Acesso administrativo insuficiente.', 1;
                        END;
                    END;

                    IF @Acao = 'CRIAR_PERFIL'
                    BEGIN
                        IF EXISTS (SELECT 1 FROM admin.PerfisAcesso WHERE Codigo = @Codigo)
                            THROW 51103, N'Já existe um perfil com esse código.', 1;
                        SET @PerfilId = NEWID();
                        INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome, Descricao, Sistema)
                        VALUES (@PerfilId, @Codigo, @Nome, @Descricao, 0);
                        SET @Novo = (SELECT @Codigo AS codigo, @Nome AS nome, @Descricao AS descricao
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
                    END
                    ELSE IF @Acao = 'EDITAR_PERFIL'
                    BEGIN
                        SELECT @Anterior = (SELECT Nome AS nome, Descricao AS descricao
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
                        FROM admin.PerfisAcesso WHERE PerfilAcessoId = @PerfilId;
                        SET @Novo = (SELECT @Nome AS nome, @Descricao AS descricao
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
                        IF @Anterior COLLATE Latin1_General_100_BIN2 <> @Novo COLLATE Latin1_General_100_BIN2
                            UPDATE admin.PerfisAcesso SET Nome = @Nome, Descricao = @Descricao, DataAlteracao = SYSUTCDATETIME()
                            WHERE PerfilAcessoId = @PerfilId;
                        ELSE
                            SELECT @Anterior = NULL, @Novo = NULL;
                    END
                    ELSE IF @Acao IN ('ATIVAR_PERFIL', 'DESATIVAR_PERFIL')
                    BEGIN
                        DECLARE @Ativar BIT = CASE WHEN @Acao = 'ATIVAR_PERFIL' THEN 1 ELSE 0 END;
                        IF @Ativar <> @PerfilAtivo
                        BEGIN
                            UPDATE admin.PerfisAcesso SET Ativo = @Ativar, DataAlteracao = SYSUTCDATETIME()
                            WHERE PerfilAcessoId = @PerfilId;
                            SET @Anterior = (SELECT @PerfilAtivo AS ativo FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                            SET @Novo = (SELECT @Ativar AS ativo FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                        END;
                    END
                    ELSE IF @Acao = 'CONCEDER_PERMISSAO'
                    BEGIN
                        INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId, ConcedidoPorUsuarioId)
                        SELECT @PerfilId, @PermissaoId, @Operador
                        WHERE NOT EXISTS (SELECT 1 FROM admin.PerfilPermissoes
                            WHERE PerfilAcessoId = @PerfilId AND PermissaoId = @PermissaoId);
                        IF @@ROWCOUNT > 0
                            SET @Novo = (SELECT @PermissaoId AS permissaoId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                    END
                    ELSE IF @Acao = 'REMOVER_PERMISSAO'
                    BEGIN
                        DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = @PerfilId AND PermissaoId = @PermissaoId;
                        IF @@ROWCOUNT > 0
                            SET @Anterior = (SELECT @PermissaoId AS permissaoId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                    END
                    ELSE IF @Acao = 'CADASTRAR_ADMINISTRADOR' AND @AdministradorId IS NULL
                    BEGIN
                        SET @AdministradorId = NEWID();
                        INSERT admin.Administradores (AdministradorId, UsuarioId, ConcedidoPorUsuarioId)
                        VALUES (@AdministradorId, @UsuarioId, @Operador);
                        SET @Novo = (SELECT @UsuarioId AS usuarioId, CAST(1 AS BIT) AS ativo FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                    END
                    ELSE IF (@Acao = 'CADASTRAR_ADMINISTRADOR' AND @AdminAtivo = 0)
                        OR @Acao = 'REVOGAR_ADMINISTRADOR'
                    BEGIN
                        DECLARE @Reativar BIT = CASE WHEN @Acao = 'CADASTRAR_ADMINISTRADOR' THEN 1 ELSE 0 END;
                        DELETE admin.AdministradorPerfis OUTPUT deleted.PerfilAcessoId INTO @PerfisRemovidos
                        WHERE AdministradorId = @AdministradorId;

                        IF @AdminAtivo <> @Reativar OR EXISTS (SELECT 1 FROM @PerfisRemovidos)
                        BEGIN
                            UPDATE admin.Administradores
                            SET Ativo = @Reativar,
                                DataConcessao = CASE WHEN @Reativar = 1 THEN SYSUTCDATETIME() ELSE DataConcessao END,
                                ConcedidoPorUsuarioId = CASE WHEN @Reativar = 1 THEN @Operador ELSE ConcedidoPorUsuarioId END,
                                DataRevogacao = CASE WHEN @Reativar = 1 THEN NULL ELSE COALESCE(DataRevogacao, SYSUTCDATETIME()) END,
                                RevogadoPorUsuarioId = CASE WHEN @Reativar = 1 THEN NULL ELSE COALESCE(RevogadoPorUsuarioId, @Operador) END,
                                Motivo = CASE WHEN @Reativar = 1 THEN NULL ELSE Motivo END
                            WHERE AdministradorId = @AdministradorId;

                            SET @Anterior = (SELECT @AdminAtivo AS ativo,
                                (SELECT PerfilId AS perfilId FROM @PerfisRemovidos ORDER BY PerfilId FOR JSON PATH) AS perfis
                                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                            SET @Novo = (SELECT @UsuarioId AS usuarioId, @Reativar AS ativo FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                        END;
                    END
                    ELSE IF @Acao = 'ATRIBUIR_PERFIL'
                    BEGIN
                        INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId, AtribuidoPorUsuarioId)
                        SELECT @AdministradorId, @PerfilId, @Operador
                        WHERE NOT EXISTS (SELECT 1 FROM admin.AdministradorPerfis
                            WHERE AdministradorId = @AdministradorId AND PerfilAcessoId = @PerfilId);
                        IF @@ROWCOUNT > 0
                            SET @Novo = (SELECT @PerfilId AS perfilId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                    END
                    ELSE IF @Acao = 'REMOVER_PERFIL'
                    BEGIN
                        DELETE admin.AdministradorPerfis WHERE AdministradorId = @AdministradorId AND PerfilAcessoId = @PerfilId;
                        IF @@ROWCOUNT > 0
                            SET @Anterior = (SELECT @PerfilId AS perfilId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                    END;

                    SET @Id = CASE WHEN @GerirPerfis = 1 THEN @PerfilId ELSE @AdministradorId END;
                    IF @Anterior IS NOT NULL OR @Novo IS NOT NULL
                        INSERT admin.AuditoriaAdministrativa
                            (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosAnteriores, DadosNovos)
                        VALUES (@Operador, @Acao, 'SISTEMA', @Entidade, CONVERT(NVARCHAR(36), @Id), @Anterior, @Novo);

                    COMMIT TRANSACTION;
                    SELECT @Id AS [Value];
                END TRY
                BEGIN CATCH
                    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
                    THROW;
                END CATCH;
                """).ToListAsync(ct);
            return new(StatusGestaoAcesso.Sucesso, ids.Single());
        }
        catch (SqlException ex) when (ex.Number is >= 51101 and <= 51104)
        {
            var status = ex.Number switch
            {
                51101 => StatusGestaoAcesso.Proibido,
                51102 => StatusGestaoAcesso.NaoEncontrado,
                51103 => StatusGestaoAcesso.Conflito,
                _ => StatusGestaoAcesso.Ocupado
            };
            return new(status, Mensagem: ex.Message);
        }
    }
}
