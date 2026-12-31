using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Application.Services.Seguranca;

public sealed class AlteracaoSenhaService(
    IHistoricoSenhaRepository credenciais,
    IHistoricoSenhaService historico,
    IAlteracaoSenhaRepository alteracoes,
    IPasswordHasher hasher)
{
    public async Task<bool> AlterarAsync(
        Guid usuarioId, Guid sessaoId, bool obrigatoria, string senhaAtual, string novaSenha,
        CancellationToken ct)
    {
        var dados = await credenciais.ObterAsync(usuarioId, 5, ct);
        if (dados is null || dados.Credencial.ExigirTroca != obrigatoria)
            return false;

        var credencial = dados.Credencial;
        if (hasher.VerificarSenhaDetalhada(senhaAtual, credencial.Hash, credencial.Algoritmo,
                credencial.Parametros) != ResultadoVerificacaoHash.SenhaCorrespondente)
            return false;

        var alteracao = await historico.PrepararAsync(usuarioId, novaSenha, ct);
        if (alteracao.Original.Credencial != credencial)
            throw new AlteracaoSenhaConcorrenteException();

        return await alteracoes.AplicarComRevogacaoAsync(sessaoId, alteracao, ct);
    }
}
