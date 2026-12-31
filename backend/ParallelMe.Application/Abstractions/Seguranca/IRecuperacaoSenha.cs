namespace ParallelMe.Application.Abstractions.Seguranca;

public interface IRecuperacaoSenha
{
    Task SolicitarAsync(string email, string enderecoIp, CancellationToken ct);
    Task<bool> RedefinirAsync(string token, string novaSenha, CancellationToken ct);
}
