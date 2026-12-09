using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Seguranca;
public sealed class HistoricoSenhaService(IHistoricoSenhaRepository repositorio,
    IPasswordHasher hasher, IPoliticaSenhaService politica, ConfiguracoesSeguranca configuracoes) : IHistoricoSenhaService
{
    public async Task<AlteracaoSenhaPreparada> PrepararAsync(Guid usuarioId, string novaSenha, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (usuarioId == Guid.Empty) throw new ArgumentException("Usuário inválido.", nameof(usuarioId));
        var limite = await configuracoes.ObterHistoricoAsync(ct);
        await politica.ValidarAsync(novaSenha, ct);
        var dados = await repositorio.ObterAsync(usuarioId, limite, ct) ?? throw new HistoricoSenhaIndisponivelException();
        Validar(novaSenha, dados.Credencial.Hash, dados.Credencial.Algoritmo, dados.Credencial.Parametros, ct);
        foreach (var anterior in dados.Anteriores)
            Validar(novaSenha, anterior.Hash, anterior.Algoritmo, anterior.Parametros, ct);
        ct.ThrowIfCancellationRequested();
        var novo = hasher.GerarHash(novaSenha);
        ct.ThrowIfCancellationRequested();
        return new(dados, novo, limite);
    }
    private void Validar(string senha, string hash, string algoritmo, string? parametros, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var resultado = hasher.VerificarSenhaDetalhada(senha, hash, algoritmo, parametros);
        ct.ThrowIfCancellationRequested();
        if (resultado == ResultadoVerificacaoHash.SenhaCorrespondente)
            throw new DadosInvalidosException("A nova senha não pode ser igual à senha atual ou às senhas anteriores protegidas.");
        if (resultado != ResultadoVerificacaoHash.SenhaDiferente)
            throw new HistoricoSenhaIndisponivelException();
    }
    public Task AplicarAsync(AlteracaoSenhaPreparada alteracao, CancellationToken ct = default) => repositorio.AplicarAsync(alteracao, ct);
}
