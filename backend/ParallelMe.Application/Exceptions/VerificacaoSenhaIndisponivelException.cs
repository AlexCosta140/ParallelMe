namespace ParallelMe.Application.Exceptions;

public sealed class VerificacaoSenhaIndisponivelException : Exception
{
    public VerificacaoSenhaIndisponivelException() : base("A verificação de segurança da senha está temporariamente indisponível.") { }
}
