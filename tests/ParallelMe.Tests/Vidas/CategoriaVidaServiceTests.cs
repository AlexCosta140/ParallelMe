using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Vidas;
namespace ParallelMe.Tests.Vidas;
public sealed class CategoriaVidaServiceTests
{
    private sealed class Repo : ICategoriaVidaRepository
    {
        public int Chamadas;
        public int Consultas;
        public CategoriaVidaRequest? Dados;
        public Guid Usuario, Id;
        public OperacaoCategoria Operacao;
        public bool IncluirInativas;
        public CancellationToken Token;
        public int TipoConsulta;
        public ResultadoCategoria Resultado = new(StatusOperacaoCategoria.Sucesso);
        public IReadOnlyList<CategoriaVidaResponse>? Lista;
        public CategoriaVidaResponse? Categoria;
        public Task<IReadOnlyList<CategoriaVidaResponse>?> ListarAsync(Guid u,bool i,CancellationToken ct=default){ Consultas++; Usuario=u; IncluirInativas=i; Token=ct; TipoConsulta=1; return Task.FromResult(Lista); }
        public Task<CategoriaVidaResponse?> ObterAsync(Guid u,Guid id,CancellationToken ct=default){ Consultas++; Usuario=u; Id=id; Token=ct; TipoConsulta=2; return Task.FromResult(Categoria); }
        public Task<ResultadoCategoria> AplicarAsync(Guid u,Guid id,OperacaoCategoria op,CategoriaVidaRequest? dados,CancellationToken ct=default) { Chamadas++; Dados=dados; Usuario=u; Id=id; Operacao=op; Token=ct; return Task.FromResult(Resultado); }
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public async Task InvalidoNaoPersiste(int caso)
    {
        var r=new Repo(); var s=new CategoriaVidaService(r); var p=new CategoriaVidaRequest {Nome="Teste"};
        p=caso switch {0=>p with {Nome=""},1=>p with {Nome="  "},2=>p with {Nome=new string('a',81)},3=>p with {Descricao=new string('a',501)},4=>p with {Icone=new string('a',101)},5=>p with {Cor="#123"},6=>p with {Cor="#GGGGGG"},7=>p with {Nome="a\0b"},8=>p with {Cor="123456"},_=>p with {Nome=null!}};
        await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.AplicarAsync(Guid.NewGuid(),Guid.Empty,OperacaoCategoria.Criar,p);}); Assert.Equal(0,r.Chamadas);
    }
    [Fact]
    public async Task NormalizaCampos()
    {
        var r=new Repo(); await new CategoriaVidaService(r).AplicarAsync(Guid.NewGuid(),Guid.Empty,OperacaoCategoria.Criar,new(){Nome=" Teste ",Descricao=" ",Icone=" user ",Cor=" #abcdef "});
        Assert.Equal("Teste",r.Dados!.Nome); Assert.Null(r.Dados.Descricao); Assert.Equal("user",r.Dados.Icone); Assert.Equal("#ABCDEF",r.Dados.Cor);
    }
    [Fact]
    public async Task AceitaLimitesExatos()
    {
        var r=new Repo(); await new CategoriaVidaService(r).AplicarAsync(Guid.NewGuid(),Guid.Empty,OperacaoCategoria.Criar,new(){Nome=new string('a',80),Descricao=new string('b',500),Icone=new string('c',100)}); Assert.Equal(1,r.Chamadas);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ConsultaIdentificadorInvalido(int caso)
    {
        var r = new Repo();
        var s = new CategoriaVidaService(r);
        await Assert.ThrowsAsync<DadosInvalidosException>(async () =>
        {
            if (caso == 0) await s.ListarAsync(Guid.Empty, false);
            else await s.ObterAsync(caso == 1 ? Guid.Empty : Guid.NewGuid(),
                caso == 2 ? Guid.Empty : Guid.NewGuid());
        });
        Assert.Equal(0, r.Consultas);
        Assert.Equal(0, r.Chamadas);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task RevisaoCoberturaOperacaoInvalida(int caso)
    {
        var r=new Repo(); var s=new CategoriaVidaService(r);
        var op=caso switch {1 or 6=>OperacaoCategoria.Editar,2=>OperacaoCategoria.Desativar,3=>OperacaoCategoria.Reativar,4=>(OperacaoCategoria)999,_=>OperacaoCategoria.Criar};
        var u=caso==0?Guid.Empty:Guid.NewGuid();
        var id=caso is 1 or 2 or 3?Guid.Empty:Guid.NewGuid();
        CategoriaVidaRequest? p=caso is 5 or 6?null:new(){Nome="Teste"};
        await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.AplicarAsync(u,id,op,p);});
        Assert.Equal(0,r.Chamadas); Assert.Equal(0,r.Consultas);
    }
    [Theory]
    [InlineData(OperacaoCategoria.Criar)]
    [InlineData(OperacaoCategoria.Editar)]
    [InlineData(OperacaoCategoria.Desativar)]
    [InlineData(OperacaoCategoria.Reativar)]
    public async Task RevisaoCoberturaOperacaoEncaminhamento(OperacaoCategoria op)
    {
        var r=new Repo {Resultado=new(StatusOperacaoCategoria.Sucesso,Guid.NewGuid())};
        var u=Guid.NewGuid(); var id=op==OperacaoCategoria.Criar?Guid.Empty:Guid.NewGuid();
        using var fonte=new CancellationTokenSource();
        CategoriaVidaRequest? p=op is OperacaoCategoria.Criar or OperacaoCategoria.Editar?new(){Nome=" Teste ",Descricao=" Descricao ",Icone=" user ",Cor=" #abcdef "}:null;
        var resultado=await new CategoriaVidaService(r).AplicarAsync(u,id,op,p,fonte.Token);
        Assert.Same(r.Resultado,resultado); Assert.Equal(1,r.Chamadas); Assert.Equal(0,r.Consultas);
        Assert.Equal(u,r.Usuario); Assert.Equal(id,r.Id); Assert.Equal(op,r.Operacao); Assert.Equal(fonte.Token,r.Token);
        if(p is null) Assert.Null(r.Dados);
        else { Assert.NotNull(r.Dados); Assert.Equal("Teste",r.Dados.Nome); Assert.Equal("Descricao",r.Dados.Descricao); Assert.Equal("user",r.Dados.Icone); Assert.Equal("#ABCDEF",r.Dados.Cor); }
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevisaoCoberturaConsultaEncaminhamento(bool listar)
    {
        var u=Guid.NewGuid(); var id=Guid.NewGuid();
        var categoria=new CategoriaVidaResponse(id,"Teste",null,null,null,0,false,true,new DateTime(2030,1,1,0,0,0,DateTimeKind.Utc),null);
        var r=new Repo {Categoria=categoria,Lista=new[]{categoria}};
        using var fonte=new CancellationTokenSource(); var s=new CategoriaVidaService(r);
        if(listar) { Assert.Same(r.Lista,await s.ListarAsync(u,true,fonte.Token)); Assert.True(r.IncluirInativas); Assert.Equal(1,r.TipoConsulta); }
        else { Assert.Same(categoria,await s.ObterAsync(u,id,fonte.Token)); Assert.Equal(id,r.Id); Assert.Equal(2,r.TipoConsulta); }
        Assert.Equal(1,r.Consultas); Assert.Equal(0,r.Chamadas); Assert.Equal(u,r.Usuario); Assert.Equal(fonte.Token,r.Token);
    }

}
