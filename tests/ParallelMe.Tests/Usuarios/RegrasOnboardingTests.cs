using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Domain.Entities.Usuarios;
namespace ParallelMe.Tests.Usuarios;
public sealed class RegrasOnboardingTests
{
    [Theory]
    [InlineData("NAO_INICIADA","INICIAR",false,true,0,null,true,"EM_ANDAMENTO")]
    [InlineData("EM_ANDAMENTO","INICIAR",false,true,0,null,false,"EM_ANDAMENTO")]
    [InlineData("NAO_INICIADA","CONCLUIR",true,false,0,null,true,"CONCLUIDA")]
    [InlineData("EM_ANDAMENTO","CONCLUIR",true,false,0,null,true,"CONCLUIDA")]
    [InlineData("CONCLUIDA","CONCLUIR",true,false,0,null,false,"CONCLUIDA")]
    [InlineData("NAO_INICIADA","PULAR",false,true,0,null,true,"IGNORADA")]
    [InlineData("NAO_INICIADA","PULAR",true,false,0,null,null,"NAO_INICIADA")]
    [InlineData("NAO_INICIADA","PULAR",false,false,0,null,null,"NAO_INICIADA")]
    [InlineData("CONCLUIDA","PULAR",false,true,0,null,null,"CONCLUIDA")]
    [InlineData("CONCLUIDA","REABRIR",false,true,0,0,true,"CONCLUIDA")]
    [InlineData("IGNORADA","REABRIR",false,true,0,0,true,"EM_ANDAMENTO")]
    [InlineData("NAO_INICIADA","REABRIR",false,true,0,0,null,"NAO_INICIADA")]
    [InlineData("EM_ANDAMENTO","REABRIR",false,true,0,0,null,"EM_ANDAMENTO")]
    [InlineData("CONCLUIDA","REABRIR",false,true,1,0,false,"CONCLUIDA")]
    [InlineData("CONCLUIDA","REABRIR",false,true,2,0,null,"CONCLUIDA")]
    [InlineData("CONCLUIDA","REABRIR",false,true,32767,32767,null,"CONCLUIDA")]
    [InlineData("NAO_INICIADA","INVALIDA",false,true,0,null,null,"NAO_INICIADA")]
    [InlineData("IGNORADA","INICIAR",false,true,0,null,null,"IGNORADA")]
    [InlineData("IGNORADA","CONCLUIR",false,true,0,null,null,"IGNORADA")]
    [InlineData("IGNORADA","PULAR",false,true,0,null,false,"IGNORADA")]
    public void Transicoes(string inicial,string acao,bool obrigatoria,bool permite,int contador,int? esperado,bool? mudou,string final)
    {
        var antes=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc); var agora=antes.AddDays(1);
        var p=new ProgressoOnboarding {Status=inicial,QuantidadeReaberturas=(short)contador,DataInicio=inicial is "EM_ANDAMENTO" or "CONCLUIDA"?antes:null,DataConclusao=inicial=="CONCLUIDA"?antes:null,DataIgnorada=inicial=="IGNORADA"?antes:null,DataReabertura=contador>0?antes:null};
        var snapshot=(p.DataInicio,p.DataConclusao,p.DataIgnorada,p.DataReabertura,p.QuantidadeReaberturas);
        Assert.Equal(mudou,RegrasOnboarding.Aplicar(new EtapaOnboarding {Obrigatoria=obrigatoria,PermitePular=permite},p,new AcaoOnboardingRequest {Acao=acao,QuantidadeReaberturasEsperada=esperado},agora));
        Assert.Equal(final,p.Status);
        if(mudou!=true) Assert.Equal(snapshot,(p.DataInicio,p.DataConclusao,p.DataIgnorada,p.DataReabertura,p.QuantidadeReaberturas));
        else if(acao=="REABRIR") { Assert.Equal(contador+1,(int)p.QuantidadeReaberturas); Assert.Equal(agora,p.DataReabertura); Assert.Equal(snapshot.DataConclusao,p.DataConclusao); }
        else if(acao=="CONCLUIR") { Assert.Equal(agora,p.DataConclusao); Assert.Equal(snapshot.DataInicio??agora,p.DataInicio); }
        else if(acao=="INICIAR") Assert.Equal(agora,p.DataInicio);
        else if(acao=="PULAR") Assert.Equal(agora,p.DataIgnorada);
    }
}
