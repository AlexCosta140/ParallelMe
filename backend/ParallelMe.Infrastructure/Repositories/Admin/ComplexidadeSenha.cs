using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.DTOs.Admin.ResultadoParametroAdministrativo;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class ComplexidadeSenha(ParallelMeDbContext db)
{
    private const string Prefixo = "SEGURANCA.SENHAS.";
    private const string Modo = Prefixo + "MODO_VERIFICACAO";
    private const string Entidade = "COMPLEXIDADE_SENHA";
    private static readonly string[] Chaves = [Prefixo + "EXIGIR_MAIUSCULA", Prefixo + "EXIGIR_MINUSCULA",
        Prefixo + "EXIGIR_NUMERO", Prefixo + "EXIGIR_ESPECIAL", Prefixo + "VERIFICAR_COMUNS",
        Prefixo + "VERIFICAR_COMPROMETIDAS", Modo];

    public sealed record Parametro(string Chave, string Valor, bool Editavel, bool Ativo, byte[] VersaoRegistro);
    public sealed record Revisao(long AuditoriaId, Guid OperadorId, DateTime DataCriacao, string Motivo,
        string? DadosAnteriores, string? DadosNovos);

    public async Task<ResultadoConfiguracao<IReadOnlyList<Parametro>>> ConsultarAsync(Guid operador, CancellationToken ct)
    {
        if (!await PermitidoAsync(operador, "SISTEMA.CONSULTAR_PARAMETROS", ct))
            return new(Proibido);
        return new(Sucesso, await LerAsync(false, ct));
    }

    public async Task<ResultadoConfiguracao<IReadOnlyList<Revisao>>> HistoricoAsync(Guid operador, int pagina, CancellationToken ct)
    {
        if (!await PermitidoAsync(operador, "SISTEMA.CONSULTAR_PARAMETROS", ct))
            return new(Proibido);
        var revisoes = await db.Database.SqlQuery<Revisao>($"""
            SELECT AuditoriaAdministrativaId AS AuditoriaId, AdministradorUsuarioId AS OperadorId,
                DataEvento AS DataCriacao, Descricao AS Motivo, DadosAnteriores, DadosNovos
            FROM admin.AuditoriaAdministrativa WHERE Entidade = {Entidade}
            """).OrderByDescending(r => r.AuditoriaId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
        return new(Sucesso, revisoes);
    }

    public async Task<ResultadoConfiguracao<IReadOnlyList<Parametro>>> AtualizarAsync(Guid operador, string modo,
        Dictionary<string, byte[]> versoes, string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, "SISTEMA.GERIR_PARAMETROS", ct) ||
            !await PermitidoAsync(operador, "SEGURANCA.GERIR_POLITICA_AUTENTICACAO", ct))
            return new(Proibido);

        motivo = motivo.Trim();
        if (motivo.Length < 10 || modo is not ("RIGOROSO" or "TOLERANTE") ||
            versoes.Count != Chaves.Length || Chaves.Any(c => !versoes.TryGetValue(c, out var v) || v is not { Length: 8 }))
            return new(Invalido);

        var atuais = await LerAsync(true, ct);
        if (atuais.Count != Chaves.Length || atuais.Any(p => !p.Ativo || !p.VersaoRegistro.AsSpan().SequenceEqual(versoes[p.Chave])))
            return new(Conflito);
        var valores = atuais.ToDictionary(p => p.Chave, p => p.Chave == Modo ? modo : "true");
        var alterados = atuais.Where(p => p.Valor != valores[p.Chave]).ToArray();
        if (alterados.Any(p => !p.Editavel))
            return new(Conflito);
        if (alterados.Length == 0)
            return new(Sucesso, atuais);

        foreach (var p in alterados)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE admin.ParametrosSistema SET Valor = {valores[p.Chave]}, DataAlteracao = SYSUTCDATETIME(),
                    AlteradoPorUsuarioId = {operador} WHERE Chave = CONVERT(varchar(150), {p.Chave})
                """, ct);

        var antes = JsonSerializer.Serialize(atuais.ToDictionary(p => p.Chave, p => p.Valor));
        var depois = JsonSerializer.Serialize(valores);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade,
                EntidadeId, Descricao, DadosAnteriores, DadosNovos)
            VALUES ({operador}, 'ALTERAR_CONFIGURACAO', 'SISTEMA', {Entidade}, 'complexidade-senha', {motivo}, {antes}, {depois})
            """, ct);
        var novos = await LerAsync(false, ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, novos);
    }

    private Task<List<Parametro>> LerAsync(bool bloquear, CancellationToken ct)
    {
        var consulta = bloquear
            ? "SELECT Chave, Valor, Editavel, Ativo, VersaoRegistro FROM admin.ParametrosSistema WITH (UPDLOCK,HOLDLOCK)"
            : "SELECT Chave, Valor, Editavel, Ativo, VersaoRegistro FROM admin.ParametrosSistema";
        return db.Database.SqlQueryRaw<Parametro>(consulta).Where(p => Chaves.Contains(p.Chave))
            .OrderBy(p => p.Chave).ToListAsync(ct);
    }

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})")
            .AnyAsync(ct);
}
