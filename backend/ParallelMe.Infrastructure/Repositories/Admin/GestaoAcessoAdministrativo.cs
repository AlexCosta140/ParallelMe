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
                EXEC admin.GerirAcessoAdministrativo @Operador = {operador}, @Acao = {acao},
                    @PerfilId = {alteracao.PerfilId}, @PermissaoId = {alteracao.PermissaoId},
                    @AdministradorId = {alteracao.AdministradorId}, @UsuarioId = {alteracao.UsuarioId},
                    @Codigo = {alteracao.Codigo}, @Nome = {alteracao.Nome}, @Descricao = {alteracao.Descricao}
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
