using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.DTOs.Admin.ResultadoParametroAdministrativo;
using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class ConfiguracoesOperacionais(ParallelMeDbContext db) : IConfiguracoesOperacionais
{
    private const string Consultar = "SISTEMA.CONSULTAR_PARAMETROS";
    private const string Gerir = "SISTEMA.GERIR_PARAMETROS";
    private const string GerirSeguranca = "SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS";
    private const string GerirAutenticacao = "SEGURANCA.GERIR_POLITICA_AUTENTICACAO";
    private const string Entidade = "CONFIGURACAO_OPERACIONAL";

    private sealed record Entrada(string Chave, int? Valor, byte[] VersaoRegistro);

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})
            """).AnyAsync(ct);

    public async Task<ResultadoConfiguracao<ConfiguracaoOperacional>> ConsultarAsync(
        Guid operador, string grupo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await PermitidoAsync(operador, Consultar, ct))
            return new(Proibido);

        var regras = Obter(grupo);
        if (regras.Count == 0)
            return new(NaoEncontrado);
        var atuais = await LerAsync(regras, bloquear: false, ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, Mapear(grupo, regras, atuais));
    }

    public async Task<ResultadoConfiguracao<IReadOnlyList<RevisaoConfiguracaoOperacional>>> HistoricoAsync(
        Guid operador, string grupo, int pagina, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await PermitidoAsync(operador, Consultar, ct))
            return new(Proibido);
        if (Obter(grupo).Count == 0)
            return new(NaoEncontrado);

        const int tamanho = 30;
        var itens = await Revisoes(grupo).OrderByDescending(r => r.AuditoriaId)
            .Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, itens);
    }

    public Task<ResultadoConfiguracao<ConfiguracaoOperacional>> AtualizarAsync(
        Guid operador, string grupo, AtualizarConfiguracaoOperacional dados, CancellationToken ct)
        => GravarAsync(operador, grupo, dados.Parametros.Select(p => new Entrada(p.Chave, p.Valor, p.VersaoRegistro)).ToArray(),
            dados.Motivo, null, ct);

    public Task<ResultadoConfiguracao<ConfiguracaoOperacional>> RestaurarAsync(
        Guid operador, string grupo, long auditoriaId, RestaurarConfiguracaoOperacional dados, CancellationToken ct)
        => GravarAsync(operador, grupo, dados.Parametros.Select(p => new Entrada(p.Chave, null, p.VersaoRegistro)).ToArray(),
            dados.Motivo, auditoriaId, ct);

    private async Task<ResultadoConfiguracao<ConfiguracaoOperacional>> GravarAsync(Guid operador, string grupo,
        IReadOnlyList<Entrada> entradas, string motivo, long? origem, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, Gerir, ct) ||
            ((grupo is ConfirmacaoEmail or RecuperacaoSenha) && !await PermitidoAsync(operador, GerirSeguranca, ct)) ||
            (GrupoDeAutenticacao(grupo) && !await PermitidoAsync(operador, GerirAutenticacao, ct)))
            return new(Proibido);

        var regras = Obter(grupo);
        if (regras.Count == 0)
            return new(NaoEncontrado);
        motivo = motivo.Trim();
        if (motivo.Length is 0 or > 500 || entradas.Count != regras.Count ||
            !regras.Select(r => r.Chave).ToHashSet(StringComparer.Ordinal).SetEquals(entradas.Select(e => e.Chave)) ||
            entradas.Any(e => e.VersaoRegistro is not { Length: 8 }))
            return new(Invalido);

        try
        {
            var atuais = await LerAsync(regras, bloquear: true, ct);
            if (atuais.Any(p => !p.Ativo || !p.Editavel))
                return new(Proibido);
            var porChave = entradas.ToDictionary(p => p.Chave, StringComparer.Ordinal);
            if (atuais.Any(p => !p.VersaoRegistro.AsSpan().SequenceEqual(porChave[p.Chave].VersaoRegistro)))
                return new(Conflito);

            var valores = porChave.ToDictionary(p => p.Key, p => p.Value.Valor, StringComparer.Ordinal);
            if (origem is long auditoriaId)
            {
                var revisao = await Revisoes(grupo).SingleOrDefaultAsync(r => r.AuditoriaId == auditoriaId, ct);
                if (revisao is null)
                    return new(NaoEncontrado);
                valores = LerValoresAnteriores(revisao.DadosAnteriores);
            }

            if (valores.Count != regras.Count || regras.Any(r =>
                !valores.TryGetValue(r.Chave, out var valor) || valor is not int inteiro || !r.Aceita(inteiro)))
                return new(Invalido);

            if (grupo == ComprimentoSenha && !ComprimentosCompativeis(valores[SenhaMinimo.Chave]!.Value,
                valores[SenhaMaximo.Chave]!.Value))
                return new(Invalido);

            var alterados = atuais.Where(p => p.Valor != valores[p.Chave]).ToArray();
            if (alterados.Length == 0)
                return new(Sucesso, Mapear(grupo, regras, atuais));

            foreach (var p in alterados)
            {
                var valor = valores[p.Chave]!.Value.ToString(CultureInfo.InvariantCulture);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE admin.ParametrosSistema SET Valor = {valor}, DataAlteracao = SYSUTCDATETIME(),
                        AlteradoPorUsuarioId = {operador}
                    WHERE Chave = CONVERT(varchar(150), {p.Chave})
                    """, ct);
            }
            var antes = JsonSerializer.Serialize(new { valores = atuais.ToDictionary(p => p.Chave, p => p.Valor) });
            var depois = JsonSerializer.Serialize(new { valores, auditoriaOrigemId = origem });
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade,
                    EntidadeId, Descricao, DadosAnteriores, DadosNovos)
                VALUES ({operador}, {(origem.HasValue ? "RESTAURAR_CONFIGURACAO" : "ALTERAR_CONFIGURACAO")},
                    'SISTEMA', {Entidade}, {grupo}, {motivo}, {antes}, {depois})
                """, ct);

            var novos = await LerAsync(regras, bloquear: false, ct);
            await tx.CommitAsync(ct);
            return new(Sucesso, Mapear(grupo, regras, novos));
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            return new(Conflito);
        }
    }

    private async Task<List<ParametroAdministrativo>> LerAsync(
        IReadOnlyList<RegraParametroOperacional> regras, bool bloquear, CancellationToken ct)
    {
        var chaves = regras.Select(r => r.Chave).ToArray();
        var sql = bloquear
            ? """
              SELECT Chave, Nome, Descricao, TRY_CONVERT(int, Valor) AS Valor, Editavel, Ativo, DataAlteracao, VersaoRegistro
              FROM admin.ParametrosSistema WITH (UPDLOCK,HOLDLOCK) WHERE TipoValor = 'INTEIRO'
              """
            : """
              SELECT Chave, Nome, Descricao, TRY_CONVERT(int, Valor) AS Valor, Editavel, Ativo, DataAlteracao, VersaoRegistro
              FROM admin.ParametrosSistema WHERE TipoValor = 'INTEIRO'
              """;
        var parametros = await db.Database.SqlQueryRaw<ParametroAdministrativo>(sql).Where(p => chaves.Contains(p.Chave))
            .OrderBy(p => p.Chave).ToListAsync(ct);
        if (parametros.Count != regras.Count || !chaves.ToHashSet(StringComparer.Ordinal).SetEquals(parametros.Select(p => p.Chave)))
            throw new ParametroSistemaIndisponivelException("O grupo contém parâmetros operacionais ausentes ou incompatíveis.");

        return parametros;
    }

    private IQueryable<RevisaoConfiguracaoOperacional> Revisoes(string grupo)
        => db.Database.SqlQuery<RevisaoConfiguracaoOperacional>($"""
            SELECT AuditoriaAdministrativaId AS AuditoriaId, AdministradorUsuarioId AS OperadorUsuarioId,
                Descricao AS Motivo, DadosAnteriores, DadosNovos, DataEvento
            FROM admin.AuditoriaAdministrativa
            WHERE Modulo = 'SISTEMA' AND Entidade = {Entidade} AND EntidadeId = {grupo}
                AND Acao IN ('ALTERAR_CONFIGURACAO', 'RESTAURAR_CONFIGURACAO')
            """);

    private static ConfiguracaoOperacional Mapear(string grupo, IReadOnlyList<RegraParametroOperacional> regras,
        IReadOnlyList<ParametroAdministrativo> parametros)
    {
        var porChave = parametros.ToDictionary(p => p.Chave, StringComparer.Ordinal);
        var resposta = regras.Select(r =>
        {
            var p = porChave[r.Chave];
            return new ParametroOperacional(p.Chave, p.Nome, p.Descricao, p.Valor, r.Minimo, r.Maximo,
                p.Editavel, p.Ativo, p.VersaoRegistro);
        }).ToArray();
        return new(grupo, resposta);
    }

    private static Dictionary<string, int?> LerValoresAnteriores(string? json)
    {
        if (json is null)
            return [];
        using var documento = JsonDocument.Parse(json);
        if (documento.RootElement.ValueKind != JsonValueKind.Object ||
            !documento.RootElement.TryGetProperty("valores", out var valores) || valores.ValueKind != JsonValueKind.Object)
            return [];

        var resultado = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var item in valores.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetInt32(out var inteiro) ||
                !resultado.TryAdd(item.Name, inteiro))
                return [];
        }
        return resultado;
    }
}
