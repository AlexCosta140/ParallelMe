namespace ParallelMe.Domain.Entities.Vidas;
public sealed class CategoriaVida
{
 public Guid CategoriaVidaId { get; set; }
 public Guid? UsuarioId { get; set; }
 public string Nome { get; set; } = "";
 public string? Descricao { get; set; }
 public string? Icone { get; set; }
 public string? Cor { get; set; }
 public short OrdemExibicao { get; set; }
 public bool EhSistema { get; set; }
 public bool Ativa { get; set; }
 public DateTime DataCriacao { get; set; }
 public DateTime? DataAlteracao { get; set; }
}
