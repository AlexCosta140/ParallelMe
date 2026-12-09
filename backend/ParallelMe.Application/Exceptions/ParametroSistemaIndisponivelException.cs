namespace ParallelMe.Application.Exceptions;

public sealed class ParametroSistemaIndisponivelException : Exception
{
    public ParametroSistemaIndisponivelException(string mensagem, Exception? inner = null)
        : base(mensagem, inner) { }
}
