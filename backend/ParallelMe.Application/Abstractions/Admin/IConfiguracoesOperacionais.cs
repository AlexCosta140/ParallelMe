using System.ComponentModel.DataAnnotations;
using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public sealed record ParametroOperacional(string Chave, string Nome, string? Descricao, int? Valor,
    int Minimo, int Maximo, bool Editavel, bool Ativo, byte[] VersaoRegistro);

public sealed record ConfiguracaoOperacional(string Grupo, IReadOnlyList<ParametroOperacional> Parametros);

public sealed record ValorOperacional(
    [Required, StringLength(150)] string Chave,
    [Required] int? Valor,
    [Required, Length(8, 8)] byte[] VersaoRegistro);

public sealed record AtualizarConfiguracaoOperacional(
    [Required, Length(1, 6)] IReadOnlyList<ValorOperacional> Parametros,
    [Required, StringLength(500)] string Motivo);

public sealed record VersaoParametroOperacional(
    [Required, StringLength(150)] string Chave,
    [Required, Length(8, 8)] byte[] VersaoRegistro);

public sealed record RestaurarConfiguracaoOperacional(
    [Required, Length(1, 6)] IReadOnlyList<VersaoParametroOperacional> Parametros,
    [Required, StringLength(500)] string Motivo);

public sealed record RevisaoConfiguracaoOperacional(long AuditoriaId, Guid? OperadorUsuarioId, string? Motivo,
    string? DadosAnteriores, string? DadosNovos, DateTime DataEvento);

public sealed record ResultadoConfiguracao<T>(ResultadoParametroAdministrativo Resultado, T? Dados = default);

public interface IConfiguracoesOperacionais
{
    Task<ResultadoConfiguracao<ConfiguracaoOperacional>> ConsultarAsync(Guid operador, string grupo, CancellationToken ct);
    Task<ResultadoConfiguracao<ConfiguracaoOperacional>> AtualizarAsync(Guid operador, string grupo,
        AtualizarConfiguracaoOperacional dados, CancellationToken ct);
    Task<ResultadoConfiguracao<IReadOnlyList<RevisaoConfiguracaoOperacional>>> HistoricoAsync(Guid operador, string grupo,
        int pagina, CancellationToken ct);
    Task<ResultadoConfiguracao<ConfiguracaoOperacional>> RestaurarAsync(Guid operador, string grupo, long auditoriaId,
        RestaurarConfiguracaoOperacional dados, CancellationToken ct);
}
