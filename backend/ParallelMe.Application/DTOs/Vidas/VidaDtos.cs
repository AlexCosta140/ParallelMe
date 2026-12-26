using System.Text.Json.Serialization;
namespace ParallelMe.Application.DTOs.Vidas;
public sealed record VidaRequest {
 [JsonRequired] public string Nome {get;init;} = "";
 public string? Descricao {get;init;}
 public Guid? CategoriaVidaId {get;init;}
 public string? Icone {get;init;}
 public string? Cor {get;init;}
 public Guid? AlternativaOrigemId {get;init;}
 public Guid? OperacaoOrigemId {get;init;}
}
public sealed record VidaFiltro(bool SomenteProprias=false,bool SomenteCompartilhadas=false,bool IncluirInativas=false,Guid? CategoriaVidaId=null);
public sealed record VidaCategoriaResponse(Guid CategoriaVidaId,string Nome,bool Ativa);
public sealed record VidaOrigemResponse(Guid VidaId, string Nome);
public sealed record VidaResponse(Guid VidaId,string Nome,string? Descricao,VidaCategoriaResponse? Categoria,string? ImagemCapaUrl,string? Icone,string? Cor,byte StatusVida,byte MeuPapel,bool SouProprietario,DateTime DataCriacao,DateTime? DataAlteracao,byte[] VersaoRegistro,bool DerivadaDeAlternativa=false,VidaOrigemResponse? Origem=null);
public sealed record VidaCapacidadeResponse(int? VidasIncluidas,int? VidasAdicionais,int? LimiteTotal,int? VidasUtilizadas,int? VidasDisponiveis,bool PodeCriarVida,bool Provisoria,bool Disponivel);
public sealed record VidaListaResponse(VidaCapacidadeResponse Capacidade,IReadOnlyList<VidaResponse> Vidas);
public enum StatusCriacaoVida { Sucesso,NaoEncontrado,CategoriaIndisponivel,LimiteAtingido,CapacidadeIndisponivel }
public sealed record ResultadoCriacaoVida(StatusCriacaoVida Status,Guid? Id=null);

public sealed record VidaEdicaoRequest {
 [JsonRequired] public string Nome {get;init;} = "";
 [JsonRequired] public string? Descricao {get;init;}
 [JsonRequired] public Guid? CategoriaVidaId {get;init;}
 [JsonRequired] public string? Icone {get;init;}
 [JsonRequired] public string? Cor {get;init;}
 [JsonRequired] public byte[] VersaoRegistro {get;init;} = Array.Empty<byte>();
}
public enum StatusEdicaoVida { Sucesso,NaoEncontrado,NaoPermitida,Inativa,CategoriaIndisponivel,VersaoDesatualizada }
public sealed record ResultadoEdicaoVida(StatusEdicaoVida Status,VidaResponse? Vida=null);
public sealed record VidaExclusaoRequest { [JsonRequired] public string NomeConfirmacao {get;init;}=""; [JsonRequired] public byte[] VersaoRegistro {get;init;}=Array.Empty<byte>(); }
public sealed record VidaRecuperacaoRequest { [JsonRequired] public byte[] VersaoRegistro {get;init;}=Array.Empty<byte>(); }
public sealed record VidaLixeiraResponse(Guid VidaId,string Nome,string? Icone,string? Cor,DateTime SolicitacaoExclusaoEm,DateTime ExclusaoDefinitivaPrevistaEm,bool PrazoExpirado,byte[] VersaoRegistro);
public sealed record VidaLixeiraListaResponse(IReadOnlyList<VidaLixeiraResponse> Vidas);
public enum StatusExclusaoVida { Sucesso,NaoEncontrado,NaoPermitida,NomeInvalido,VersaoDesatualizada,JaSolicitada }
public sealed record ResultadoExclusaoVida(StatusExclusaoVida Status,VidaLixeiraResponse? Vida=null);
public enum StatusRecuperacaoVida { Sucesso,NaoEncontrado,NaoPermitida,PrazoExpirado,VersaoDesatualizada,LimiteAtingido,CapacidadeIndisponivel }
public sealed record ResultadoRecuperacaoVida(StatusRecuperacaoVida Status,VidaResponse? Vida=null);
public sealed record VidaAtivacaoRequest { [JsonRequired] public byte[] VersaoRegistro {get;init;}=Array.Empty<byte>(); }
public enum StatusAtivacaoVida { Sucesso,NaoEncontrado,NaoPermitida,EstadoInvalido,VersaoDesatualizada,LimiteAtingido,CapacidadeIndisponivel }
public sealed record ResultadoAtivacaoVida(StatusAtivacaoVida Status,VidaResponse? Vida=null);
public sealed record ResultadoAdequacaoVida(bool Disponivel,IReadOnlyList<Guid> Inativadas);
