using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.IA;

public sealed record PersonalidadeIaOpcao(Guid PersonalidadeId, string Codigo, string Nome, string? Descricao);

public sealed record PersonalidadeIaEfetiva(Guid PersonalidadeId, string Codigo, string Nome, int Escopo,
    string? EstiloPersonalizado);

public sealed record PersonalidadeIaRequest(Guid PersonalidadeId, [StringLength(1000)] string? EstiloPersonalizado);

public enum ResultadoPersonalidadeIa { Sucesso, NaoEncontrada, ConfiguracaoInvalida }
