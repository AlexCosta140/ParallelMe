namespace ParallelMe.Application.DTOs.Usuarios;
public sealed record PreferenciasUsuarioResponse(string TemaAplicativo, string Idioma, bool FusoHorarioAutomatico, string? FusoHorarioId, string FormatoData, byte FormatoRelogio, bool AltoContraste, bool MovimentoReduzido, decimal EscalaTexto, bool LeitorTelaAprimorado)
{
    public static PreferenciasUsuarioResponse Padrao { get; } = new("AUTO", "pt-BR", true, null, "DD/MM/YYYY", 24, false, false, 1.00m, false);
}
