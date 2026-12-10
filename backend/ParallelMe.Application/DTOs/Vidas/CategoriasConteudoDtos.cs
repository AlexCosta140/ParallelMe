using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Vidas;

public sealed record CategoriaConteudo(Guid CategoriaId, string Nome, string? Descricao, string? Icone,
    string? Cor, int OrdemExibicao, bool CategoriaSistema, bool Ativa);

public sealed class CategoriaConteudoRequest
{
    [Required, StringLength(100)]
    public string Nome { get; init; } = "";

    [StringLength(500)]
    public string? Descricao { get; init; }

    [StringLength(100)]
    public string? Icone { get; init; }

    [StringLength(20)]
    public string? Cor { get; init; }

    public int OrdemExibicao { get; init; }
}

public enum TipoCategoriaConteudo : byte { Historia = 1, Memoria = 2 }
public enum ResultadoCategoriaConteudo { Sucesso, NaoEncontrada, Proibida, NomeEmUso }
