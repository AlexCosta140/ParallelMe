using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class ParametrosAdministrativos(ParallelMeDbContext db) : IParametrosAdministrativos
{
    private const string Consultar = "SISTEMA.CONSULTAR_PARAMETROS";
    private const string Gerir = "SISTEMA.GERIR_PARAMETROS";
    private const string PrazoVidas = "VIDAS.EXCLUSAO.PRAZO_RECUPERACAO_DIAS";
    private const string PrazoAnexos = "ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS";
    private static readonly string[] Chaves = [ValidacaoDadosPessoais.ChaveIdadeMinima, PrazoVidas, PrazoAnexos];

    private IQueryable<int> Permitido(Guid operador, string permissao) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})
        """);

    public async Task<IReadOnlyList<ParametroAdministrativo>?> ListarAsync(Guid operador, CancellationToken ct)
    {
        var permitido = Permitido(operador, Consultar);
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQueryRaw<ParametroAdministrativo>("""
            SELECT Chave, Nome, Descricao, TRY_CONVERT(int, Valor) AS Valor, Editavel, Ativo, DataAlteracao, VersaoRegistro
            FROM admin.ParametrosSistema WHERE TipoValor = 'INTEIRO'
            """).Where(p => Chaves.Contains(p.Chave) && permitido.Any()).OrderBy(p => p.Chave).ToListAsync(ct);
    }

    public async Task<(ResultadoParametroAdministrativo Resultado, IReadOnlyList<RevisaoParametroAdministrativo> Revisoes)>
        HistoricoAsync(Guid operador, string chave, int pagina, CancellationToken ct)
    {
        var permitido = Permitido(operador, Consultar);
        if (!await permitido.AnyAsync(ct))
            return (ResultadoParametroAdministrativo.Proibido, []);

        if (!Chaves.Contains(chave, StringComparer.Ordinal))
            return (ResultadoParametroAdministrativo.NaoEncontrado, []);

        var parametro = db.ParametrosSistema.AsNoTracking()
            .Where(p => p.Chave == chave && p.TipoValor == "INTEIRO");
        if (!await parametro.AnyAsync(ct))
            return (ResultadoParametroAdministrativo.NaoEncontrado, []);

        const int tamanhoPagina = 30;
        var revisoes = await Revisoes(chave).Where(r => permitido.Any() && parametro.Any())
            .OrderByDescending(r => r.DataAlteracao).ThenByDescending(r => r.AuditoriaId)
            .Skip((pagina - 1) * tamanhoPagina).Take(tamanhoPagina).ToListAsync(ct);

        return (ResultadoParametroAdministrativo.Sucesso, revisoes);
    }

    private IQueryable<RevisaoParametroAdministrativo> Revisoes(string chave) =>
        db.Database.SqlQuery<RevisaoParametroAdministrativo>($"""
            SELECT AuditoriaAdministrativaId AS AuditoriaId, AdministradorUsuarioId AS OperadorUsuarioId,
                TRY_CONVERT(int, JSON_VALUE(DadosAnteriores, '$.valor')) AS ValorAnterior,
                TRY_CONVERT(int, JSON_VALUE(DadosNovos, '$.valor')) AS ValorNovo,
                Descricao AS Motivo, DataEvento AS DataAlteracao,
                TRY_CONVERT(bigint, JSON_VALUE(DadosNovos, '$.auditoriaOrigemId')) AS AuditoriaOrigemId
            FROM admin.AuditoriaAdministrativa WITH (READCOMMITTEDLOCK)
            WHERE Acao = 'ALTERAR_PARAMETRO' AND Modulo = 'SISTEMA' AND Entidade = 'PARAMETRO' AND EntidadeId = {chave}
            """);

    public Task<ResultadoParametroAdministrativo> AtualizarAsync(Guid operador, string chave,
        AtualizarParametroAdministrativo dados, CancellationToken ct)
        => GravarAsync(operador, chave, dados.Valor, dados.VersaoRegistro, dados.Motivo, null, ct);

    public Task<ResultadoParametroAdministrativo> RestaurarAsync(Guid operador, string chave, long auditoriaId,
        RestaurarParametroAdministrativo dados, CancellationToken ct)
        => GravarAsync(operador, chave, null, dados.VersaoRegistro, dados.Motivo, auditoriaId, ct);

    private async Task<ResultadoParametroAdministrativo> GravarAsync(Guid operador, string chave, int? valorSolicitado,
        byte[] versaoRegistro, string motivo, long? auditoriaOrigemId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Permitido(operador, Gerir).AnyAsync(ct))
            return ResultadoParametroAdministrativo.Proibido;
        if (!Chaves.Contains(chave, StringComparer.Ordinal))
            return ResultadoParametroAdministrativo.NaoEncontrado;

        motivo = motivo.Trim();
        if (versaoRegistro.Length != 8 || motivo.Length is 0 or > 500)
            return ResultadoParametroAdministrativo.Invalido;
        var atual = await db.Database.SqlQuery<ParametroAdministrativo>($"""
            SELECT Chave, Nome, Descricao, TRY_CONVERT(int, Valor) AS Valor, Editavel, Ativo, DataAlteracao, VersaoRegistro
            FROM admin.ParametrosSistema WITH (UPDLOCK,HOLDLOCK)
            WHERE Chave = CONVERT(varchar(150), {chave}) AND TipoValor = 'INTEIRO'
            """).SingleOrDefaultAsync(ct);
        if (atual is null)
            return ResultadoParametroAdministrativo.NaoEncontrado;
        if (!atual.Ativo || !atual.Editavel)
            return ResultadoParametroAdministrativo.Proibido;
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versaoRegistro))
            return ResultadoParametroAdministrativo.Conflito;

        if (auditoriaOrigemId is long origem)
        {
            var revisao = await Revisoes(chave).SingleOrDefaultAsync(r => r.AuditoriaId == origem, ct);
            if (revisao is null)
                return ResultadoParametroAdministrativo.NaoEncontrado;
            valorSolicitado = revisao.ValorAnterior;
        }

        if (valorSolicitado is not int valor || !ValorValido(chave, valor))
            return ResultadoParametroAdministrativo.Invalido;

        if (atual.Valor == valor)
            return ResultadoParametroAdministrativo.Sucesso;

        var novo = valor.ToString(CultureInfo.InvariantCulture);
        var antes = JsonSerializer.Serialize(new { valor = atual.Valor });
        var depois = JsonSerializer.Serialize(new { valor, auditoriaOrigemId });
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE admin.ParametrosSistema SET Valor = {novo}, DataAlteracao = SYSUTCDATETIME(), AlteradoPorUsuarioId = {operador}
            WHERE Chave = CONVERT(varchar(150), {chave});

            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                Descricao, DadosAnteriores, DadosNovos)
            VALUES ({operador}, 'ALTERAR_PARAMETRO', 'SISTEMA', 'PARAMETRO', {chave}, {motivo}, {antes}, {depois});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoParametroAdministrativo.Sucesso;
    }

    private static bool ValorValido(string chave, int valor) => chave switch
    {
        ValidacaoDadosPessoais.ChaveIdadeMinima => valor is >= 18 and <= 120,
        PrazoVidas or PrazoAnexos => valor > 0 && valor <= (DateTime.MaxValue - DateTime.UtcNow).TotalDays,
        _ => false
    };
}
