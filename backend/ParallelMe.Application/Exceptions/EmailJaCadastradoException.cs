namespace ParallelMe.Application.Exceptions;

public class EmailJaCadastradoException : Exception
{
    public EmailJaCadastradoException()
        : base("Já existe uma conta cadastrada com este e-mail.")
    {
    }
}