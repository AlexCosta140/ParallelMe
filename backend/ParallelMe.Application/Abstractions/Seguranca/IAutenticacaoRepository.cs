using ParallelMe.Domain.Entities.Seguranca;

namespace ParallelMe.Application.Abstractions.Seguranca;

public interface IAutenticacaoRepository
{
    // Implementações antigas não podem autorizar um login sem revalidação.
    Task<bool> ConfirmarLoginAsync(CredencialAutenticacao original, Sessao sessao,
        TokenAtualizacao tokenAtualizacao, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Confirmação transacional não implementada.");

    async Task<ResultadoConfirmacaoLogin> ConfirmarLoginComFatorAsync(CredencialAutenticacao original, Sessao sessao,
        TokenAtualizacao token, string? segundoFator, CancellationToken ct)
        => await ConfirmarLoginAsync(original, sessao, token, ct)
            ? ResultadoConfirmacaoLogin.Sucesso : ResultadoConfirmacaoLogin.Invalido;

    Task CriarSessaoAsync(
        Sessao sessao,
        TokenAtualizacao tokenAtualizacao,
        CancellationToken cancellationToken = default);

    Task<Sessao?> ObterSessaoPorIdAsync(
        Guid sessaoId,
        CancellationToken cancellationToken = default);

    Task<Sessao?> ObterSessaoAtivaPorIdAsync(
        Guid sessaoId,
        CancellationToken cancellationToken = default);

    Task EncerrarSessaoAsync(
        Guid sessaoId,
        string motivo,
        CancellationToken cancellationToken = default);

    Task EncerrarTodasSessoesAsync(
        Guid usuarioId,
        string motivo,
        CancellationToken cancellationToken = default);

    // Em transação externa, o chamador deve efetuar rollback em qualquer falha.
    Task EncerrarOutrasSessoesAsync(Guid usuarioId, Guid sessaoPreservadaId,
        string motivo, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Revogação seletiva não implementada.");

    Task<RotacaoTokenResultado> RotacionarTokenAsync(
        byte[] hashTokenAtual,
        byte[] novoHashToken,
        DateTime novaDataExpiracao,
        CancellationToken cancellationToken = default);
}

public enum ResultadoRotacaoToken
{
    Sucesso = 1,
    TokenInvalido = 2,
    TokenExpirado = 3,
    SessaoEncerrada = 4,
    TokenReutilizado = 5
}

public sealed record RotacaoTokenResultado(
    ResultadoRotacaoToken Resultado,
    Guid? UsuarioId = null,
    Guid? SessaoId = null,
    DateTime? DataExpiracaoSessao = null,
    bool ExigirTrocaSenha = false
);


public enum ResultadoConfirmacaoLogin { Sucesso, Invalido, FatorObrigatorio, FatorInvalido }
