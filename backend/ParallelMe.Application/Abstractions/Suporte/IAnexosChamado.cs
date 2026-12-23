namespace ParallelMe.Application.Abstractions.Suporte;

public enum AcessoAnexoChamado { Solicitante, Atendente }
public enum StatusAnexoChamado { Sucesso, Proibido, NaoEncontrado, Invalido, Conflito, Finalizado, Limite }

public sealed record ResultadoAnexoChamado<T>(StatusAnexoChamado Status, T? Dados = default);
public sealed record AnexoChamado(Guid AnexoChamadoId, Guid? MensagemChamadoId, string NomeArquivo,
    long TamanhoBytes, DateTime DataEnvio, bool NotaInterna);
public sealed record ConteudoAnexoChamado(string NomeArquivo, byte[] Conteudo);

public interface IAnexosChamado
{
    const int LimiteArquivo = 5 * 1024 * 1024;

    Task<ResultadoAnexoChamado<IReadOnlyList<AnexoChamado>>> ListarAsync(Guid usuario, Guid chamado,
        AcessoAnexoChamado acesso, int pagina, CancellationToken ct, Guid? mensagemId = null);
    Task<ResultadoAnexoChamado<ConteudoAnexoChamado>> BaixarAsync(Guid usuario, Guid chamado, Guid anexo,
        AcessoAnexoChamado acesso, CancellationToken ct);
    Task<StatusAnexoChamado> EnviarAsync(Guid usuario, Guid chamado, Guid anexo, Guid? mensagem,
        AcessoAnexoChamado acesso, string nome, byte[] conteudo, CancellationToken ct);
}
