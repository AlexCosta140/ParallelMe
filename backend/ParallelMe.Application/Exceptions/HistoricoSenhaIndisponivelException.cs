namespace ParallelMe.Application.Exceptions;
public sealed class HistoricoSenhaIndisponivelException : Exception
{
    public HistoricoSenhaIndisponivelException() : base("Não foi possível validar o histórico de senhas.") { }
}
