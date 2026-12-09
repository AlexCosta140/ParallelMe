using ParallelMe.Application.DTOs.Seguranca;

namespace ParallelMe.Application.Abstractions.Seguranca;

public interface ITokenService
{
    TokenAcessoGerado GerarTokenAcesso(
        Guid usuarioId,
        Guid sessaoId,
        bool exigeTrocaSenha);

    RefreshTokenGerado GerarRefreshToken();

    byte[] CalcularHashRefreshToken(string token);
}