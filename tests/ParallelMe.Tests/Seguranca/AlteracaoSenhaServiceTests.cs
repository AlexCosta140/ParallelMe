using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Seguranca;

public sealed class AlteracaoSenhaServiceTests
{
    private const string SenhaAtual = "AtualTeste!845";
    private const string NovaSenha = "OutraTeste!946";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AplicaAlteracaoSomenteAposValidarSenhaAtual(bool obrigatoria)
    {
        var dependencias = new Dependencias(obrigatoria);
        var alterou = await dependencias.Servico.AlterarAsync(
            dependencias.UsuarioId, dependencias.SessaoId, obrigatoria, SenhaAtual, NovaSenha, default);

        Assert.True(alterou);
        Assert.True(dependencias.RevogacaoSolicitada);
    }

    [Theory]
    [InlineData(false, "Incorreta!736")]
    [InlineData(true, SenhaAtual)]
    public async Task RejeitaSenhaIncorretaOuModalidadeIncompativel(bool rotaObrigatoria, string senha)
    {
        var dependencias = new Dependencias(obrigatoria: false);
        var alterou = await dependencias.Servico.AlterarAsync(
            dependencias.UsuarioId, dependencias.SessaoId, rotaObrigatoria, senha, NovaSenha, default);

        Assert.False(alterou);
        Assert.False(dependencias.HistoricoConsultado);
        Assert.False(dependencias.RevogacaoSolicitada);
    }

    [Fact]
    public async Task RejeitaCredencialTrocadaEntreVerificacaoEPreparacao()
    {
        var dependencias = new Dependencias(obrigatoria: false) { SimularConcorrencia = true };
        await Assert.ThrowsAsync<AlteracaoSenhaConcorrenteException>(() =>
            dependencias.Servico.AlterarAsync(
                dependencias.UsuarioId, dependencias.SessaoId, false, SenhaAtual, NovaSenha, default));

        Assert.False(dependencias.RevogacaoSolicitada);
    }

    private sealed class Dependencias : IHistoricoSenhaRepository, IHistoricoSenhaService, IAlteracaoSenhaRepository
    {
        private readonly PasswordHasher hasher = new();
        private readonly HistoricoSenhaDados dados;

        public Guid UsuarioId { get; } = Guid.NewGuid();
        public Guid SessaoId { get; } = Guid.NewGuid();
        public AlteracaoSenhaService Servico { get; }
        public bool SimularConcorrencia { get; init; }
        public bool HistoricoConsultado { get; private set; }
        public bool RevogacaoSolicitada { get; private set; }

        public Dependencias(bool obrigatoria)
        {
            var hash = hasher.GerarHash(SenhaAtual);
            dados = new(UsuarioId, new(hash.PasswordHash, hash.AlgoritmoHash, hash.ParametrosHash,
                DateTime.UtcNow, null, obrigatoria), []);
            Servico = new(this, this, this, hasher);
        }

        public Task<HistoricoSenhaDados?> ObterAsync(Guid usuarioId, int limite, CancellationToken ct)
            => Task.FromResult<HistoricoSenhaDados?>(dados);

        public Task<AlteracaoSenhaPreparada> PrepararAsync(Guid usuarioId, string novaSenha, CancellationToken ct)
        {
            HistoricoConsultado = true;
            var original = SimularConcorrencia
                ? dados with { Credencial = dados.Credencial with { Alteracao = DateTime.UtcNow } }
                : dados;
            return Task.FromResult(new AlteracaoSenhaPreparada(original, hasher.GerarHash(novaSenha), 5));
        }

        public Task AplicarAsync(AlteracaoSenhaPreparada alteracao, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<bool> AplicarComRevogacaoAsync(Guid sessaoId, AlteracaoSenhaPreparada alteracao, CancellationToken ct)
        {
            Assert.Equal(SessaoId, sessaoId);
            Assert.Equal(UsuarioId, alteracao.Original.UsuarioId);
            RevogacaoSolicitada = true;
            return Task.FromResult(true);
        }
    }
}
