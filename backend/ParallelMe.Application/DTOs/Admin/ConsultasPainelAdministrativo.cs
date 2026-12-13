namespace ParallelMe.Application.DTOs.Admin;

public sealed record PermissaoCatalogoAdministrativo(Guid PermissaoId, string Codigo, string Nome,
    string Modulo, string? Descricao, bool Ativa);

public sealed record AdministradorCatalogo(Guid AdministradorId, Guid UsuarioId, string? Nome, bool Ativo,
    DateTime DataConcessao, DateTime? DataRevogacao, IReadOnlyList<PerfilDoAdministrador> Perfis);

public sealed record PerfilDoAdministrador(Guid PerfilId, string Codigo, string Nome, bool Ativo);

public sealed record EventoAuditoriaAdministrativa(long EventoId, Guid? OperadorUsuarioId,
    string Acao, string Modulo, string? Entidade, string? EntidadeId, DateTime DataEvento);

public sealed record ContagemPainelAdministrativo(string Chave, long Total);
