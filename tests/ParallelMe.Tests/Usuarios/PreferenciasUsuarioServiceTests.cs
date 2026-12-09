using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Usuarios;
namespace ParallelMe.Tests.Usuarios;
public sealed class PreferenciasUsuarioServiceTests
{
    private sealed class Repo : IPreferenciasUsuarioRepository
    {
        public PreferenciasUsuarioResponse? Dados;
        public Task<PreferenciasUsuarioResponse?> ObterAsync(Guid id,CancellationToken ct=default) => Task.FromResult<PreferenciasUsuarioResponse?>(PreferenciasUsuarioResponse.Padrao);
        public Task<bool> AtualizarAsync(Guid id,PreferenciasUsuarioResponse dados,CancellationToken ct=default) { Dados=dados; return Task.FromResult(true); }
    }
    private static AtualizarPreferenciasUsuarioRequest Criar(string tema="AUTO",string idioma="pt-BR",string data="DD/MM/YYYY",byte relogio=24,decimal escala=1m,bool automatico=true,string? fuso=null) => new()
    { TemaAplicativo=tema,Idioma=idioma,FormatoData=data,FormatoRelogio=relogio,EscalaTexto=escala,FusoHorarioAutomatico=automatico,FusoHorarioId=fuso };
    [Theory]
    [InlineData("tema")]
    [InlineData("idioma")]
    [InlineData("data")]
    [InlineData("relogio")]
    [InlineData("escalaBaixa")]
    [InlineData("escalaAlta")]
    [InlineData("precisao")]
    [InlineData("fusoAusente")]
    [InlineData("fusoInvalido")]
    [InlineData("fusoWindows")]
    public async Task InvalidoNaoPersiste(string caso)
    {
        var r=new Repo(); var s=new PreferenciasUsuarioService(r);
        var p=caso switch { "tema"=>Criar(tema:"X"),"idioma"=>Criar(idioma:"X"),"data"=>Criar(data:"X"),"relogio"=>Criar(relogio:13),"escalaBaixa"=>Criar(escala:0.79m),"escalaAlta"=>Criar(escala:2.01m),"precisao"=>Criar(escala:1.001m),"fusoAusente"=>Criar(automatico:false),"fusoWindows"=>Criar(automatico:false,fuso:"Eastern Standard Time"),_=>Criar(automatico:false,fuso:"Invalid/Zone") };
        await Assert.ThrowsAsync<DadosInvalidosException>(async ()=> { await s.AtualizarAsync(Guid.NewGuid(),p); }); Assert.Null(r.Dados);
    }
    [Theory]
    [InlineData("America/Sao_Paulo")]
    [InlineData("Europe/London")]
    public async Task IanaValido(string fuso)
    { var r=new Repo(); Assert.True(await new PreferenciasUsuarioService(r).AtualizarAsync(Guid.NewGuid(),Criar(automatico:false,fuso:fuso))); Assert.Equal(fuso,r.Dados!.FusoHorarioId); }
    [Fact]
    public async Task AutomaticoDescartaFuso()
    { var r=new Repo(); Assert.True(await new PreferenciasUsuarioService(r).AtualizarAsync(Guid.NewGuid(),Criar(fuso:"Invalid/Zone"))); Assert.Equal(PreferenciasUsuarioResponse.Padrao,r.Dados); }
}
