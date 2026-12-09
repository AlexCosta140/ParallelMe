namespace ParallelMe.Domain.Entities.Admin;

public sealed class ParametroSistema
{
    public Guid ParametroSistemaId { get; private set; }
    public string Chave { get; private set; } = null!;
    public string Nome { get; private set; } = null!;
    public string? Descricao { get; private set; }
    public string? Valor { get; private set; }
    public string TipoValor { get; private set; } = null!;
    public string Grupo { get; private set; } = null!;
    public bool Editavel { get; private set; }
    public bool Ativo { get; private set; }
    public DateTime DataCriacao { get; private set; }
    public DateTime? DataAlteracao { get; private set; }
    public Guid? AlteradoPorUsuarioId { get; private set; }
    private ParametroSistema() { }
}
