namespace ParallelMe.Application.Exceptions;

public class DadosInvalidosException : ArgumentException
{
    public DadosInvalidosException(string mensagem)
        : base(mensagem)
    {
    }
}