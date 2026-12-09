namespace ParallelMe.Application.Exceptions;
public sealed class AlteracaoSenhaConcorrenteException : Exception
{
    public AlteracaoSenhaConcorrenteException() : base("A credencial foi alterada. Reinicie a operação.") { }
}
