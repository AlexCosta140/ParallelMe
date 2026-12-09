namespace ParallelMe.Application.Abstractions.Seguranca;
public interface IPoliticaSenhaService
{
    Task ValidarAsync(string? senha, CancellationToken cancellationToken = default);
}
