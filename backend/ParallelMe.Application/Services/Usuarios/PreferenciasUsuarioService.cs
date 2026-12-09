using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Usuarios;
public sealed class PreferenciasUsuarioService(IPreferenciasUsuarioRepository repo) : IPreferenciasUsuarioService
{
    public Task<PreferenciasUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default) => repo.ObterAsync(id, ct);
    public Task<bool> AtualizarAsync(Guid id, AtualizarPreferenciasUsuarioRequest p, CancellationToken ct = default)
    {
        if (p.TemaAplicativo is not ("AUTO" or "CLARO" or "ESCURO") ||
            p.Idioma is not ("pt-BR" or "en-US" or "es-ES") ||
            p.FormatoData is not ("DD/MM/YYYY" or "MM/DD/YYYY" or "YYYY-MM-DD") ||
            p.FormatoRelogio is not (12 or 24) || p.EscalaTexto is < 0.80m or > 2.00m ||
            decimal.Round(p.EscalaTexto, 2) != p.EscalaTexto)
            throw new DadosInvalidosException("Preferências inválidas.");
        string? fuso = null;
        if (!p.FusoHorarioAutomatico)
        {
            fuso = p.FusoHorarioId;
            if (string.IsNullOrWhiteSpace(fuso) || fuso.Length > 100 ||
                !TimeZoneInfo.TryConvertIanaIdToWindowsId(fuso, out _) ||
                !TimeZoneInfo.TryFindSystemTimeZoneById(fuso, out _))
                throw new DadosInvalidosException("Informe um fuso horário IANA válido.");
        }
        return repo.AtualizarAsync(id, new PreferenciasUsuarioResponse(p.TemaAplicativo, p.Idioma, p.FusoHorarioAutomatico, fuso, p.FormatoData, p.FormatoRelogio, p.AltoContraste, p.MovimentoReduzido, p.EscalaTexto, p.LeitorTelaAprimorado), ct);
    }
}
