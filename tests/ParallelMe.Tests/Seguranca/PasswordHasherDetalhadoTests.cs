using System.Text.Json;
using System.Text.Json.Nodes;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Seguranca;

public class PasswordHasherDetalhadoTests
{
    private const string Senha = "Exemplo7!abc";
    private readonly PasswordHasher hasher = new();
    private static readonly PasswordHashResult Hash = new PasswordHasher().GerarHash(Senha);

    [Fact]
    public void SenhaCorretaEIncorreta()
    {
        Assert.Equal(ResultadoVerificacaoHash.SenhaCorrespondente, Verificar(Senha));
        Assert.Equal(ResultadoVerificacaoHash.SenhaDiferente, Verificar("Outra8!abc"));
        Assert.True(hasher.VerificarSenha(Senha, Hash.PasswordHash, Hash.AlgoritmoHash, Hash.ParametrosHash));
        Assert.False(hasher.VerificarSenha("Outra8!abc", Hash.PasswordHash, Hash.AlgoritmoHash, Hash.ParametrosHash));
    }

    [Fact]
    public void GeracaoPreservaFormatoESaltAleatorio()
    {
        var outro = hasher.GerarHash(Senha);
        Assert.Equal("PBKDF2-HMAC-SHA256", outro.AlgoritmoHash);
        Assert.Equal(32, Convert.FromBase64String(outro.PasswordHash).Length);
        using var doc = JsonDocument.Parse(outro.ParametrosHash);
        Assert.Equal(600000, doc.RootElement.GetProperty("iterations").GetInt32());
        Assert.Equal(16, Convert.FromBase64String(doc.RootElement.GetProperty("salt").GetString()!).Length);
        Assert.NotEqual(Hash.PasswordHash, outro.PasswordHash);
        Assert.Equal(ResultadoVerificacaoHash.SenhaCorrespondente,
            hasher.VerificarSenhaDetalhada(Senha, outro.PasswordHash, outro.AlgoritmoHash, outro.ParametrosHash));
    }

    [Theory]
    [InlineData("Argon2id")]
    [InlineData("ASP.NETCorePasswordHasher")]
    [InlineData("DESCONHECIDO")]
    public void AlgoritmoNaoSuportado(string algoritmo)
    {
        Assert.Equal(ResultadoVerificacaoHash.AlgoritmoNaoSuportado,
            hasher.VerificarSenhaDetalhada(Senha, Hash.PasswordHash, algoritmo, Hash.ParametrosHash));
        Assert.False(hasher.VerificarSenha(Senha, Hash.PasswordHash, algoritmo, Hash.ParametrosHash));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void JsonInvalido(string? json) => ConferirInvalido(Hash.PasswordHash, json);

    [Theory]
    [InlineData("iterations", "\"600000\"")]
    [InlineData("iterations", "null")]
    [InlineData("iterations", "99999")]
    [InlineData("iterations", "2000001")]
    [InlineData("iterations", "2147483648")]
    [InlineData("hashLength", "\"32\"")]
    [InlineData("hashLength", "true")]
    [InlineData("hashLength", "31")]
    [InlineData("salt", "\"!\"")]
    [InlineData("salt", "\"AA==\"")]
    [InlineData("prf", "\"HMAC-SHA1\"")]
    public void MetadadoInvalido(string chave, string valor)
    {
        var json = JsonNode.Parse(Hash.ParametrosHash)!.AsObject();
        json[chave] = JsonNode.Parse(valor);
        ConferirInvalido(Hash.PasswordHash, json.ToJsonString());
    }

    [Theory]
    [InlineData("!")]
    [InlineData("AA==")]
    [InlineData("")]
    public void HashInvalido(string hash) => ConferirInvalido(hash, Hash.ParametrosHash);

    [Fact]
    public void MetadadoDuplicado() => ConferirInvalido(Hash.PasswordHash,
        Hash.ParametrosHash.Insert(1, "\"iterations\":600000,"));

    [Fact]
    public void ImplementacaoLegadaNaoAfirmaSenhaDiferente()
    {
        IPasswordHasher legado = new Legado();
        Assert.Equal(ResultadoVerificacaoHash.DadosHashInvalidos,
            legado.VerificarSenhaDetalhada(Senha, Hash.PasswordHash, Hash.AlgoritmoHash, Hash.ParametrosHash));
    }

    private ResultadoVerificacaoHash Verificar(string senha) =>
        hasher.VerificarSenhaDetalhada(senha, Hash.PasswordHash, Hash.AlgoritmoHash, Hash.ParametrosHash);

    private void ConferirInvalido(string hash, string? json)
    {
        Assert.Equal(ResultadoVerificacaoHash.DadosHashInvalidos,
            hasher.VerificarSenhaDetalhada(Senha, hash, Hash.AlgoritmoHash, json));
        Assert.False(hasher.VerificarSenha(Senha, hash, Hash.AlgoritmoHash, json));
    }

    private sealed class Legado : IPasswordHasher
    {
        public PasswordHashResult GerarHash(string senha) => throw new NotSupportedException();
        public bool VerificarSenha(string senha, string passwordHash, string algoritmoHash, string? parametrosHash) => false;
    }
}
