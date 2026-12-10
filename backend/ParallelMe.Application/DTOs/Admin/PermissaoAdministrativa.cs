namespace ParallelMe.Application.DTOs.Admin;

public sealed record PermissaoAdministrativa(string Codigo, string Nome, string Modulo);

public sealed record PerfilAdministrativo(Guid PerfilId, string Codigo, string Nome, string? Descricao,
    bool Sistema, bool Ativo, IReadOnlyList<PermissaoDoPerfil> Permissoes);

public sealed record PermissaoDoPerfil(string Codigo, string Nome, string Modulo, bool Ativa);
