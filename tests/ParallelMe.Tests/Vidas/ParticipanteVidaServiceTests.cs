using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Vidas;
namespace ParallelMe.Tests.Vidas;
public sealed class ParticipanteVidaServiceTests {
 private sealed class Fake:IParticipanteVidaRepository {
  public Task<HistoricoParticipantesVidaResponse?> HistoricoAsync(Guid usuarioId, Guid vidaId, HistoricoParticipantesVidaFiltro filtro, CancellationToken ct = default) { Chamadas++; return Task.FromResult<HistoricoParticipantesVidaResponse?>(null); }
  public int Chamadas; public Guid Usuario,Vida,Alvo; public byte Papel; public CancellationToken Token;
  public Task<ParticipanteVidaListaResponse?> ListarAsync(Guid u,Guid v,CancellationToken ct=default){Chamadas++;return Task.FromResult<ParticipanteVidaListaResponse?>(null);}
  public Task<ResultadoOperacaoParticipanteVida> AlterarPapelAsync(Guid u,Guid v,Guid p,AlterarPapelParticipanteVidaRequest d,CancellationToken ct=default){Papel=d.Papel;return Registrar(u,v,p,ct);}
  public Task<ResultadoOperacaoParticipanteVida> RemoverAsync(Guid u,Guid v,Guid p,CancellationToken ct=default)=>Registrar(u,v,p,ct);
  public Task<ResultadoOperacaoParticipanteVida> SairAsync(Guid u,Guid v,CancellationToken ct=default)=>Registrar(u,v,Guid.Empty,ct);
  private Task<ResultadoOperacaoParticipanteVida> Registrar(Guid u,Guid v,Guid p,CancellationToken ct){Chamadas++;Usuario=u;Vida=v;Alvo=p;Token=ct;return Task.FromResult(new ResultadoOperacaoParticipanteVida(StatusOperacaoParticipanteVida.Sucesso));}
 }
 [Theory][InlineData(0)][InlineData(1)][InlineData(4)][InlineData(255)] public async Task PapelInvalido(int papel){var f=new Fake();var s=new ParticipanteVidaService(f);await Assert.ThrowsAsync<DadosInvalidosException>(async()=>await s.AlterarPapelAsync(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),new(){Papel=(byte)papel}));Assert.Equal(0,f.Chamadas);}
 [Theory][InlineData(2)][InlineData(3)] public async Task PapelValido(int papel){var f=new Fake();var u=Guid.NewGuid();var v=Guid.NewGuid();var p=Guid.NewGuid();using var c=new CancellationTokenSource();var r=await new ParticipanteVidaService(f).AlterarPapelAsync(u,v,p,new(){Papel=(byte)papel},c.Token);Assert.Equal(StatusOperacaoParticipanteVida.Sucesso,r.Status);Assert.Equal(u,f.Usuario);Assert.Equal(v,f.Vida);Assert.Equal(p,f.Alvo);Assert.Equal((byte)papel,f.Papel);Assert.Equal(c.Token,f.Token);}
 [Fact] public async Task IdInvalido(){var f=new Fake();var s=new ParticipanteVidaService(f);await Assert.ThrowsAsync<DadosInvalidosException>(async()=>await s.RemoverAsync(Guid.NewGuid(),Guid.NewGuid(),Guid.Empty));Assert.Equal(0,f.Chamadas);}
 [Fact] public async Task Saida(){var f=new Fake();var u=Guid.NewGuid();var v=Guid.NewGuid();await new ParticipanteVidaService(f).SairAsync(u,v);Assert.Equal(u,f.Usuario);Assert.Equal(v,f.Vida);Assert.Equal(1,f.Chamadas);}
}
