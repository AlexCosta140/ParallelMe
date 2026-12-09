using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Domain.Entities.Usuarios;
namespace ParallelMe.Application.Services.Usuarios;
public static class RegrasOnboarding
{
    // Retorna null para conflito, false para repetição sem alteração e true para mudança.
    public static bool? Aplicar(EtapaOnboarding e, ProgressoOnboarding p, AcaoOnboardingRequest r, DateTime agora)
    {
        var s = p.Status;
        switch (r.Acao)
        {
            case "INICIAR":
                if (s is "EM_ANDAMENTO" or "CONCLUIDA") return false;
                if (s != "NAO_INICIADA") return null;
                p.Status = "EM_ANDAMENTO"; p.DataInicio ??= agora; break;
            case "CONCLUIR":
                if (s == "CONCLUIDA") return false;
                if (s is not ("NAO_INICIADA" or "EM_ANDAMENTO")) return null;
                p.Status = "CONCLUIDA"; p.DataInicio ??= agora; p.DataConclusao = agora; break;
            case "PULAR":
                if (e.Obrigatoria || !e.PermitePular) return null;
                if (s == "IGNORADA") return false;
                if (s is not ("NAO_INICIADA" or "EM_ANDAMENTO")) return null;
                p.Status = "IGNORADA"; p.DataIgnorada = agora; break;
            case "REABRIR":
                if (r.QuantidadeReaberturasEsperada == p.QuantidadeReaberturas - 1 && p.QuantidadeReaberturas > 0) return false;
                if (r.QuantidadeReaberturasEsperada != p.QuantidadeReaberturas || p.QuantidadeReaberturas == short.MaxValue || s is not ("CONCLUIDA" or "IGNORADA")) return null;
                p.QuantidadeReaberturas++; p.DataReabertura = agora;
                if (s == "IGNORADA") { p.Status = "EM_ANDAMENTO"; p.DataInicio ??= agora; }
                break;
            default: return null;
        }
        return true;
    }
}
