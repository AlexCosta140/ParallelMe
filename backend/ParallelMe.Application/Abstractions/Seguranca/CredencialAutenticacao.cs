using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Application.Abstractions.Seguranca;

public sealed record CredencialAutenticacao(Guid UsuarioId, string EmailNormalizado,
    string Hash, string Algoritmo, string? Parametros, DateTime UltimaAlteracao,
    DateTime? Alteracao, bool ExigirTroca)
{
    public static CredencialAutenticacao Obter(Usuario usuario, Credencial credencial) =>
        new(usuario.UsuarioId, usuario.EmailNormalizado, credencial.PasswordHash,
            credencial.AlgoritmoHash, credencial.ParametrosHash,
            credencial.DataUltimaAlteracaoSenha, credencial.DataAlteracao,
            credencial.ExigirTrocaSenha);

    public override string ToString() => "CredencialAutenticacao [dados protegidos]";
}
