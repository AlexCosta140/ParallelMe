using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Vidas;
namespace ParallelMe.Tests.Vidas;
public sealed class VidaServiceTests {
private sealed class VidaFake : IVidaRepository {
 public int ChamadasAtivacao, ChamadasCapacidade, Operacao;
 public Guid VidaAtivada;
 public VidaAtivacaoRequest? Ativacao;
 public CancellationToken Token;
 public VidaCapacidadeResponse? Capacidade;
 public ResultadoAtivacaoVida ResultadoAtivacao = new(StatusAtivacaoVida.VersaoDesatualizada);
 public Task<VidaCapacidadeResponse?> ObterCapacidadeAsync(Guid usuarioId,CancellationToken ct=default)
 { ChamadasCapacidade++; Usuario=usuarioId; Token=ct; return Task.FromResult(Capacidade); }
 public Task<ResultadoAtivacaoVida> InativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>RegistrarAtivacao(usuarioId,id,dados,ct,1);
 public Task<ResultadoAtivacaoVida> ReativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>RegistrarAtivacao(usuarioId,id,dados,ct,2);
 private Task<ResultadoAtivacaoVida> RegistrarAtivacao(Guid u,Guid id,VidaAtivacaoRequest dados,CancellationToken ct,int op)
 { ChamadasAtivacao++; Usuario=u; VidaAtivada=id; Ativacao=dados; Token=ct; Operacao=op; return Task.FromResult(ResultadoAtivacao); }
 public Task<ResultadoExclusaoVida> SolicitarExclusaoAsync(Guid usuarioId,Guid id,VidaExclusaoRequest dados,CancellationToken ct=default) => throw new NotSupportedException("Fake reservado aos testes anteriores.");
 public Task<VidaLixeiraListaResponse?> ListarLixeiraAsync(Guid usuarioId,CancellationToken ct=default) => throw new NotSupportedException("Fake reservado aos testes anteriores.");
 public Task<VidaLixeiraResponse?> ObterLixeiraAsync(Guid usuarioId,Guid id,CancellationToken ct=default) => throw new NotSupportedException("Fake reservado aos testes anteriores.");
 public Task<ResultadoRecuperacaoVida> RecuperarAsync(Guid usuarioId,Guid id,VidaRecuperacaoRequest dados,CancellationToken ct=default) => throw new NotSupportedException("Fake reservado aos testes anteriores.");
 public VidaEdicaoRequest? Edicao;
 public Guid IdEditado;
 public StatusEdicaoVida StatusEdicao = StatusEdicaoVida.Sucesso;
 public Task<ResultadoEdicaoVida> EditarAsync(Guid usuarioId,Guid id,VidaEdicaoRequest dados,CancellationToken ct=default) {
 Usuario=usuarioId; IdEditado=id; Edicao=dados;
 return Task.FromResult(new ResultadoEdicaoVida(StatusEdicao,StatusEdicao==StatusEdicaoVida.Sucesso?new VidaResponse(id,dados.Nome,dados.Descricao,null,null,dados.Icone,dados.Cor,1,1,true,DateTime.UtcNow,DateTime.UtcNow,new byte[]{1,2,3,4,5,6,7,8}):null));
 }
 public Guid Id=Guid.NewGuid(), Usuario;
 public VidaRequest? Dados;
 public VidaFiltro? Filtro;
 public StatusCriacaoVida Status = StatusCriacaoVida.Sucesso;
 public Task<ResultadoCriacaoVida> CriarAsync(Guid u,VidaRequest dados,CancellationToken ct=default) {Usuario=u;Dados=dados;return Task.FromResult(new ResultadoCriacaoVida(Status,Id));}
 public Task<VidaResponse?> ObterAsync(Guid u,Guid id,CancellationToken ct=default) {Usuario=u;return Task.FromResult<VidaResponse?>(id==Id?new(Id,"Teste",null,null,null,null,null,1,1,true,DateTime.UtcNow,null,new byte[8]):null);}
 public Task<VidaListaResponse?> ListarAsync(Guid u,VidaFiltro filtro,CancellationToken ct=default) {Usuario=u;Filtro=filtro;return Task.FromResult<VidaListaResponse?>(new(new(2,0,2,0,2,true,true,true),Array.Empty<VidaResponse>()));}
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
 [InlineData(10)]
 [InlineData(11)]
 public async Task CriacaoInvalida(int caso) {
 var r=new VidaFake(); var s=new VidaService(r); var p=new VidaRequest{Nome="Teste"};
 p=caso switch {0=>p with {Nome=""},1=>p with {Nome="  "},2=>p with {Nome=null!},3=>p with {Nome=new string('a',121)},4=>p with {Descricao=new string('a',1001)},5=>p with {Icone=new string('a',101)},6=>p with {Cor="#123"},7=>p with {Cor="#GGGGGG"},8=>p with {Nome="a\0b"},9=>p with {CategoriaVidaId=Guid.Empty},10=>null!,_=>p};
 await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.CriarAsync(caso==11?Guid.Empty:Guid.NewGuid(),p);}); Assert.Equal(Guid.Empty,r.Usuario);
 }
 [Fact] public async Task Normaliza() {var r=new VidaFake();await new VidaService(r).CriarAsync(Guid.NewGuid(),new(){Nome=" Teste ",Descricao=" ",Icone=" user ",Cor=" #abcdef "});Assert.Equal("Teste",r.Dados!.Nome);Assert.Null(r.Dados.Descricao);Assert.Equal("user",r.Dados.Icone);Assert.Equal("#ABCDEF",r.Dados.Cor);Assert.Null(r.Dados.CategoriaVidaId);}
 [Fact] public async Task LimitesExatos() {var r=new VidaFake();await new VidaService(r).CriarAsync(Guid.NewGuid(),new(){Nome=new string('a',120),Descricao=new string('b',1000),Icone=new string('c',100)});Assert.NotNull(r.Dados);}
 [Fact] public async Task FiltrosInvalidos() {var r=new VidaFake();var s=new VidaService(r);var u=Guid.NewGuid();await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.ListarAsync(u,new(true,true));});await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.ListarAsync(u,new(CategoriaVidaId:Guid.Empty));});await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.ObterAsync(u,Guid.Empty);});Assert.Equal(Guid.Empty,r.Usuario);}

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
 [InlineData(10)]
 [InlineData(11)]
 [InlineData(12)]
 [InlineData(13)]
 [InlineData(14)]
 [InlineData(15)]
 public async Task EdicaoInvalida(int caso) {
 var r=new VidaFake(); var s=new VidaService(r); var p=new VidaEdicaoRequest{Nome="Teste",VersaoRegistro=new byte[8]};
 p=caso switch {0=>p with {Nome=""},1=>p with {Nome="  "},2=>p with {Nome=null!},3=>p with {Nome=new string('a',121)},4=>p with {Descricao=new string('a',1001)},5=>p with {Icone=new string('a',101)},6=>p with {Cor="#123"},7=>p with {Cor="#GGGGGG"},8=>p with {Nome="a\0b"},9=>p with {CategoriaVidaId=Guid.Empty},10=>p with {VersaoRegistro=null!},11=>p with {VersaoRegistro=new byte[7]},12=>p with {VersaoRegistro=new byte[9]},13=>null!,_=>p};
 await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.EditarAsync(caso==14?Guid.Empty:Guid.NewGuid(),caso==15?Guid.Empty:r.Id,p);}); Assert.Null(r.Edicao);
 }
 [Fact] public async Task EdicaoNormaliza() {var r=new VidaFake();var u=Guid.NewGuid();var v=new byte[8];await new VidaService(r).EditarAsync(u,r.Id,new(){Nome=" Teste ",Descricao=" ",Icone=" user ",Cor=" #abcdef ",VersaoRegistro=v});Assert.Equal(u,r.Usuario);Assert.Equal(r.Id,r.IdEditado);Assert.Equal("Teste",r.Edicao!.Nome);Assert.Null(r.Edicao.Descricao);Assert.Equal("user",r.Edicao.Icone);Assert.Equal("#ABCDEF",r.Edicao.Cor);Assert.Equal(v,r.Edicao.VersaoRegistro);Assert.NotSame(v,r.Edicao.VersaoRegistro);}


 [Theory]
 [InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)][InlineData(5)][InlineData(6)][InlineData(7)][InlineData(8)][InlineData(9)][InlineData(10)]
 public async Task ExclusaoInvalida(int caso) {
 var r=new VidaFake(); var s=new VidaService(r); var p=new VidaExclusaoRequest{NomeConfirmacao="Teste",VersaoRegistro=new byte[8]};
 p=caso switch {0=>p with {NomeConfirmacao=""},1=>p with {NomeConfirmacao=" "},2=>p with {NomeConfirmacao=null!},3=>p with {NomeConfirmacao=new string('a',121)},4=>p with {NomeConfirmacao="a\0b"},5=>p with {VersaoRegistro=null!},6=>p with {VersaoRegistro=new byte[7]},7=>p with {VersaoRegistro=new byte[9]},8=>null!,_=>p};
 await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.SolicitarExclusaoAsync(caso==9?Guid.Empty:Guid.NewGuid(),caso==10?Guid.Empty:r.Id,p);});
 }
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)][InlineData(5)]
 public async Task RecuperacaoInvalida(int caso) {
 var r=new VidaFake(); var s=new VidaService(r); var p=new VidaRecuperacaoRequest{VersaoRegistro=new byte[8]};
 p=caso switch {0=>null!,1=>p with {VersaoRegistro=null!},2=>p with {VersaoRegistro=new byte[7]},3=>p with {VersaoRegistro=new byte[9]},_=>p};
 await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.RecuperarAsync(caso==4?Guid.Empty:Guid.NewGuid(),caso==5?Guid.Empty:r.Id,p);});
 }
 [Fact] public async Task LixeiraIdentificadoresInvalidos(){var s=new VidaService(new VidaFake());await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.ListarLixeiraAsync(Guid.Empty);});await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.ObterLixeiraAsync(Guid.NewGuid(),Guid.Empty);});await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await s.ObterLixeiraAsync(Guid.Empty,Guid.NewGuid());});}

 [Theory]
 [InlineData(1,0)]
 [InlineData(1,1)]
 [InlineData(1,2)]
 [InlineData(1,3)]
 [InlineData(1,4)]
 [InlineData(1,5)]
 [InlineData(1,6)]
 [InlineData(2,0)]
 [InlineData(2,1)]
 [InlineData(2,2)]
 [InlineData(2,3)]
 [InlineData(2,4)]
 [InlineData(2,5)]
 [InlineData(2,6)]

 public async Task RevisaoCoberturaAtivacaoInvalida(int op,int caso)
 {
  var r=new VidaFake(); var s=new VidaService(r);
  var u=caso==0?Guid.Empty:Guid.NewGuid(); var id=caso==1?Guid.Empty:r.Id;
  var p=new VidaAtivacaoRequest { VersaoRegistro=new byte[8] };
  p=caso switch {2=>null!,3=>p with {VersaoRegistro=null!},4=>p with {VersaoRegistro=[]},5=>p with {VersaoRegistro=new byte[7]},6=>p with {VersaoRegistro=new byte[9]},_=>p};
  await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{if(op==1) await s.InativarAsync(u,id,p); else await s.ReativarAsync(u,id,p);});
  Assert.Equal(0,r.ChamadasAtivacao); Assert.Equal(Guid.Empty,r.Usuario);
 }
 [Theory]
 [InlineData(1)]
 [InlineData(2)]
 public async Task RevisaoCoberturaAtivacaoEncaminhamento(int op)
 {
  var r=new VidaFake(); var s=new VidaService(r); var u=Guid.NewGuid();
  using var fonte=new CancellationTokenSource();
  var p=new VidaAtivacaoRequest {VersaoRegistro=[1,2,3,4,5,6,7,8]};
  var resultado=op==1?await s.InativarAsync(u,r.Id,p,fonte.Token):await s.ReativarAsync(u,r.Id,p,fonte.Token);
  Assert.Same(r.ResultadoAtivacao,resultado); Assert.Equal(1,r.ChamadasAtivacao);
  Assert.Equal(op,r.Operacao); Assert.Equal(u,r.Usuario); Assert.Equal(r.Id,r.VidaAtivada); Assert.Equal(fonte.Token,r.Token);
  Assert.NotNull(r.Ativacao); Assert.NotSame(p.VersaoRegistro,r.Ativacao.VersaoRegistro); Assert.Equal(p.VersaoRegistro,r.Ativacao.VersaoRegistro);
 }
 [Fact]
 public async Task RevisaoCoberturaCapacidadeUsuarioInvalido()
 {
  var r=new VidaFake(); await Assert.ThrowsAsync<DadosInvalidosException>(async()=>{await new VidaService(r).ObterCapacidadeAsync(Guid.Empty);});
  Assert.Equal(0,r.ChamadasCapacidade);
 }
 [Theory]
 [InlineData(0)]
 [InlineData(1)]
 [InlineData(2)]
 public async Task RevisaoCoberturaCapacidadeEncaminhamento(int caso)
 {
  var r=new VidaFake {Capacidade=caso switch {0=>new(2,1,3,1,2,true,false,true),1=>new(null,null,null,1,null,false,false,false),_=>null}};
  var u=Guid.NewGuid(); using var fonte=new CancellationTokenSource();
  var resultado=await new VidaService(r).ObterCapacidadeAsync(u,fonte.Token);
  Assert.Same(r.Capacidade,resultado); Assert.Equal(1,r.ChamadasCapacidade); Assert.Equal(u,r.Usuario); Assert.Equal(fonte.Token,r.Token);
 }

}
