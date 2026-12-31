namespace ParallelMe.Application.Abstractions.Admin;

public enum AcaoGestaoAcesso
{
    CriarPerfil,
    EditarPerfil,
    AtivarPerfil,
    DesativarPerfil,
    ConcederPermissao,
    RemoverPermissao,
    CadastrarAdministrador,
    RevogarAdministrador,
    AtribuirPerfil,
    RemoverPerfil
}

public sealed record AlteracaoAcesso(AcaoGestaoAcesso Acao, Guid? PerfilId = null, Guid? PermissaoId = null,
    Guid? AdministradorId = null, Guid? UsuarioId = null, string? Codigo = null,
    string? Nome = null, string? Descricao = null);

public enum StatusGestaoAcesso { Sucesso, Proibido, NaoEncontrado, Conflito, Ocupado }

public sealed record ResultadoGestaoAcesso(StatusGestaoAcesso Status, Guid? Id = null, string? Mensagem = null);

public interface IGestaoAcessoAdministrativo
{
    Task<ResultadoGestaoAcesso> ExecutarAsync(Guid operador, AlteracaoAcesso alteracao, CancellationToken ct);
}
