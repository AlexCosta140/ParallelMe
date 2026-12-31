using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using apiParallelMe.Services;
using ParallelMe.Infrastructure.Data;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/ia/modo-conversa")]
public sealed class ModoConversaAdminController(ParallelMeDbContext db) : ControllerBase
{
    private const string Permissao = "IA.GERIR_MODO_CONVERSA";
    private const string Acao = "ALTERAR_MODO_CONVERSA";
    private ModoConversa Modos => HttpContext.RequestServices.GetRequiredService<ModoConversa>();

    [HttpGet]
    public async Task<IActionResult> Obter(CancellationToken ct)
    {
        if (!Identificar(out var operador)) return Unauthorized();
        if (!await Permitido(operador).AnyAsync(ct)) return Forbid();

        var registro = await LerRegistroAsync(bloquear: false, ct);
        var modos = Modos;
        var efetivo = await modos.ObterAsync(ct);
        return Ok(new
        {
            Chave = ModoConversa.Chave,
            Modo = registro?.Valor ?? ModoConversa.Servidor,
            ModoEfetivo = efetivo.Codigo,
            Origem = efetivo.ControladoPeloPainel ? "PAINEL" : "SERVIDOR",
            modos.ChaveOpenAiConfigurada,
            DisponivelParaAlterar = modos.EmProducao && registro?.Ativo == true,
            ConfiguracaoInstalada = registro is not null,
            modos.EmProducao,
            DataAlteracao = registro?.DataAlteracao,
            VersaoRegistro = registro?.VersaoRegistro
        });
    }

    [HttpPut]
    public async Task<IActionResult> Alterar(AlterarModoConversa dados, CancellationToken ct)
    {
        if (!Identificar(out var operador)) return Unauthorized();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Permitido(operador).AnyAsync(ct)) return Forbid();

        var modos = Modos;
        if (!modos.EmProducao)
            return Conflict(new { codigo = "IA_MODO_APENAS_PRODUCAO" });

        var motivo = dados.Motivo.Trim();
        if (dados.Modo is not (ModoConversa.Desativada or ModoConversa.Demonstracao or ModoConversa.Real)
            || motivo.Length is < 10 or > 500 || dados.VersaoRegistro.Length != 8)
            return BadRequest(new { codigo = "IA_MODO_INVALIDO" });

        var registro = await LerRegistroAsync(bloquear: true, ct);
        if (registro?.Ativo != true)
            return Conflict(new { codigo = "IA_MODO_PAINEL_INDISPONIVEL" });
        if (!registro.VersaoRegistro.AsSpan().SequenceEqual(dados.VersaoRegistro))
            return Conflict(new { codigo = "IA_CONFIGURACAO_DESATUALIZADA" });
        if (dados.Modo == ModoConversa.Real && !modos.ChaveOpenAiConfigurada)
            return Conflict(new { codigo = "IA_CHAVE_OPENAI_AUSENTE" });
        if (registro.Valor == dados.Modo)
            return NoContent();

        var anterior = JsonSerializer.Serialize(new
        {
            modo = registro.Valor,
            efetivo = modos.Resolver(registro.Valor ?? ModoConversa.Desativada).Codigo
        });
        var novo = JsonSerializer.Serialize(new
        {
            modo = dados.Modo,
            efetivo = modos.Resolver(dados.Modo).Codigo
        });

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE admin.ParametrosSistema
            SET Valor = {dados.Modo}, DataAlteracao = SYSUTCDATETIME(), AlteradoPorUsuarioId = {operador}
            WHERE Chave = CONVERT(varchar(150), {ModoConversa.Chave});

            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                Descricao, DadosAnteriores, DadosNovos)
            VALUES ({operador}, {Acao}, 'IA', 'PARAMETRO', {ModoConversa.Chave}, {motivo}, {anterior}, {novo});
            """, ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpGet("historico")]
    public async Task<IActionResult> Historico([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador)) return Unauthorized();
        var permitido = Permitido(operador);
        if (!await permitido.AnyAsync(ct)) return Forbid();

        const int tamanhoPagina = 30;
        var registros = await db.Database.SqlQuery<RevisaoModo>($"""
            SELECT a.AuditoriaAdministrativaId AS AuditoriaId, a.DataEvento AS DataAlteracao,
                a.AdministradorUsuarioId AS OperadorUsuarioId,
                NULLIF(TRIM(CONCAT(u.Nome, N' ', u.Sobrenome)), N'') AS Operador,
                JSON_VALUE(a.DadosAnteriores, '$.modo') AS ModoAnterior,
                JSON_VALUE(a.DadosNovos, '$.modo') AS ModoNovo,
                a.Descricao AS Motivo
            FROM admin.AuditoriaAdministrativa a
            LEFT JOIN usuarios.Usuarios u ON u.UsuarioId = a.AdministradorUsuarioId
            WHERE a.Acao = {Acao} AND a.Modulo = 'IA' AND a.Entidade = 'PARAMETRO'
                AND a.EntidadeId = {ModoConversa.Chave}
            """).Where(_ => permitido.Any())
            .OrderByDescending(a => a.DataAlteracao).ThenByDescending(a => a.AuditoriaId)
            .Skip((pagina - 1) * tamanhoPagina).Take(tamanhoPagina).ToListAsync(ct);
        return Ok(registros);
    }

    private IQueryable<int> Permitido(Guid operador) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
        """);

    private bool Identificar(out Guid operador)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;

    private Task<RegistroModo?> LerRegistroAsync(bool bloquear, CancellationToken ct)
    {
        if (bloquear)
            return db.Database.SqlQuery<RegistroModo>($"""
                SELECT Valor, Ativo, DataAlteracao, VersaoRegistro FROM admin.ParametrosSistema WITH (UPDLOCK,HOLDLOCK)
                WHERE Chave = CONVERT(varchar(150), {ModoConversa.Chave}) AND TipoValor = 'TEXTO'
                """).SingleOrDefaultAsync(ct);

        return db.Database.SqlQuery<RegistroModo>($"""
            SELECT Valor, Ativo, DataAlteracao, VersaoRegistro FROM admin.ParametrosSistema
            WHERE Chave = CONVERT(varchar(150), {ModoConversa.Chave}) AND TipoValor = 'TEXTO'
            """).SingleOrDefaultAsync(ct);
    }

    private sealed record RegistroModo(string? Valor, bool Ativo, DateTime? DataAlteracao, byte[] VersaoRegistro);
    private sealed record RevisaoModo(long AuditoriaId, DateTime DataAlteracao, Guid? OperadorUsuarioId,
        string? Operador, string? ModoAnterior, string? ModoNovo, string? Motivo);

    public sealed record AlterarModoConversa(
        [Required, StringLength(20)] string Modo,
        [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro,
        [Required, StringLength(500, MinimumLength = 10)] string Motivo);
}
