namespace ParallelMe.Application.Exceptions;

public class PoliticasObrigatoriasIndisponiveisException : Exception
{
    public PoliticasObrigatoriasIndisponiveisException(string mensagem)
        : base(mensagem)
    {
    }
}