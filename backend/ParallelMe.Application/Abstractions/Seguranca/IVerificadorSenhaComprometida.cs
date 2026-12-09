namespace ParallelMe.Application.Abstractions.Seguranca;
public enum ResultadoVerificacaoSenha { NaoEncontrada, Comprometida, Indisponivel }
public interface IVerificadorSenhaComprometida
{
    Task<ResultadoVerificacaoSenha> VerificarAsync(string senha, int timeoutSegundos, CancellationToken cancellationToken = default);
}
