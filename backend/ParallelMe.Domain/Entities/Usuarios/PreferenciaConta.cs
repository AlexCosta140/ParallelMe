namespace ParallelMe.Domain.Entities.Usuarios;

public sealed class PreferenciaConta
{
    public Guid UsuarioId { get; set; }
    public string TemaAplicativo { get; set; } = "AUTO";
    public string Idioma { get; set; } = "pt-BR";
    public bool FusoHorarioAutomatico { get; set; } = true;
    public string? FusoHorarioId { get; set; } = null;
    public string FormatoData { get; set; } = "DD/MM/YYYY";
    public byte FormatoRelogio { get; set; } = 24;
    public bool AltoContraste { get; set; } = false;
    public bool MovimentoReduzido { get; set; } = false;
    public decimal EscalaTexto { get; set; } = 1.00m;
    public bool LeitorTelaAprimorado { get; set; } = false;
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
}
