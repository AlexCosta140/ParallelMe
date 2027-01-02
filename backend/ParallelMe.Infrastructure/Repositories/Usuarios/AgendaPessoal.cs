using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public sealed class AgendaPessoal(ParallelMeDbContext db)
{
    private IQueryable<ItemAgendaPessoal> Itens(Guid usuario) => db.Database.SqlQuery<ItemAgendaPessoal>($"""
        SELECT ItemAgendaId, Titulo, Anotacao, DataInicial, Horario, Fuso, Repeticao, Serie, AlteradoEm, Versao
        FROM usuarios.ItensAgendaPessoal WHERE UsuarioId = {usuario}
        """);

    public async Task<ListaAgendaPessoal> ListarAsync(Guid usuario, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return new([], []);
        var itens = await Itens(usuario).OrderByDescending(i => i.AlteradoEm).ThenBy(i => i.ItemAgendaId).ToListAsync(ct);
        var vistas = await db.Database.SqlQuery<OcorrenciaVistaAgenda>($"""
            SELECT v.ItemAgendaId, v.Dia, v.VistoEm
            FROM usuarios.OcorrenciasVistasAgendaPessoal v
            JOIN usuarios.ItensAgendaPessoal i ON i.ItemAgendaId = v.ItemAgendaId
            WHERE i.UsuarioId = {usuario}
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(itens, vistas);
    }

    public Task<ItemAgendaPessoal?> ObterAsync(Guid usuario, Guid id, CancellationToken ct) =>
        Itens(usuario).SingleOrDefaultAsync(i => i.ItemAgendaId == id, ct);

    public async Task<GravacaoAgenda> CriarAsync(Guid usuario, Guid id, DadosItemAgenda dados, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return new(ResultadoAgenda.NaoEncontrado);

        var atual = await ObterAsync(usuario, id, ct);
        if (atual is not null)
            return Igual(atual, dados) && atual.Titulo == dados.Titulo && atual.Anotacao == dados.Anotacao
                ? new(ResultadoAgenda.Sucesso, atual) : new(ResultadoAgenda.Conflito);
        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.ItensAgendaPessoal WITH (UPDLOCK, HOLDLOCK) WHERE ItemAgendaId = {id}
            """).AnyAsync(ct))
            return new(ResultadoAgenda.Conflito);
        if (await Itens(usuario).CountAsync(ct) >= 250)
            return new(ResultadoAgenda.Limite);
        if (!InicioValido(dados))
            return new(ResultadoAgenda.DataInvalida);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT usuarios.ItensAgendaPessoal
                (ItemAgendaId, UsuarioId, Titulo, Anotacao, DataInicial, Horario, Fuso, Repeticao, Serie)
            VALUES ({id}, {usuario}, {dados.Titulo}, {dados.Anotacao}, {dados.DataInicial},
                {dados.Horario}, {dados.Fuso}, {dados.Repeticao}, {Guid.NewGuid()})
            """, ct);
        var gravado = await ObterAsync(usuario, id, ct);
        await tx.CommitAsync(ct);
        return new(ResultadoAgenda.Sucesso, gravado);
    }

    public async Task<GravacaoAgenda> AlterarAsync(Guid usuario, Guid id, byte[] versao, DadosItemAgenda dados, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return new(ResultadoAgenda.NaoEncontrado);

        var atual = await ObterAsync(usuario, id, ct);
        if (atual is null)
            return new(ResultadoAgenda.NaoEncontrado);
        if (!atual.Versao.AsSpan().SequenceEqual(versao))
            return new(ResultadoAgenda.Conflito);

        var mudouHorario = !Igual(atual, dados);
        if (mudouHorario && !InicioValido(dados))
            return new(ResultadoAgenda.DataInvalida);
        var serie = mudouHorario ? Guid.NewGuid() : atual.Serie;
        if (mudouHorario)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE usuarios.OcorrenciasVistasAgendaPessoal WHERE ItemAgendaId = {id}
                """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.ItensAgendaPessoal SET Titulo = {dados.Titulo}, Anotacao = {dados.Anotacao},
                DataInicial = {dados.DataInicial}, Horario = {dados.Horario}, Fuso = {dados.Fuso},
                Repeticao = {dados.Repeticao}, Serie = {serie}, AlteradoEm = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario} AND ItemAgendaId = {id}
            """, ct);
        var gravado = await ObterAsync(usuario, id, ct);
        await tx.CommitAsync(ct);
        return new(ResultadoAgenda.Sucesso, gravado);
    }

    public async Task<ResultadoAgenda> ExcluirAsync(Guid usuario, Guid id, byte[] versao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return ResultadoAgenda.NaoEncontrado;

        var atual = await ObterAsync(usuario, id, ct);
        if (atual is null)
            return ResultadoAgenda.Sucesso;
        if (!atual.Versao.AsSpan().SequenceEqual(versao))
            return ResultadoAgenda.Conflito;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE usuarios.ItensAgendaPessoal WHERE UsuarioId = {usuario} AND ItemAgendaId = {id}
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoAgenda.Sucesso;
    }

    public async Task<ResultadoAgenda> MarcarVistaAsync(Guid usuario, Guid id, Guid serie, DateOnly dia, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return ResultadoAgenda.NaoEncontrado;

        var item = await ObterAsync(usuario, id, ct);
        if (item is null)
            return ResultadoAgenda.NaoEncontrado;
        if (item.Serie != serie)
            return ResultadoAgenda.Conflito;
        if (item.DataInicial is not { } inicio || item.Horario is not { } hora || item.Fuso is null || dia < inicio ||
            (item.Repeticao == "UNICA" && dia != inicio) || (item.Repeticao == "MENSAL" && dia.Day != inicio.Day) ||
            TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(item.Fuso)).DateTime <
                dia.ToDateTime(hora))
            return ResultadoAgenda.DataInvalida;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF NOT EXISTS (SELECT 1 FROM usuarios.OcorrenciasVistasAgendaPessoal WHERE ItemAgendaId = {id} AND Dia = {dia})
                INSERT usuarios.OcorrenciasVistasAgendaPessoal (ItemAgendaId, Dia) VALUES ({id}, {dia})
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoAgenda.Sucesso;
    }

    private Task<bool> BloquearUsuarioAsync(Guid usuario, CancellationToken ct) => db.Database.SqlQuery<int>($"""
        SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK)
        WHERE UsuarioId = {usuario} AND StatusConta = 2 AND EmailConfirmado = 1
        """).AnyAsync(ct);

    private static bool Igual(ItemAgendaPessoal atual, DadosItemAgenda dados) =>
        atual.DataInicial == dados.DataInicial && atual.Horario == dados.Horario &&
        atual.Fuso == dados.Fuso && atual.Repeticao == dados.Repeticao;

    private static bool InicioValido(DadosItemAgenda dados) => dados.Repeticao == "UNICA" ||
        (dados.Fuso is not null && dados.DataInicial >= DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(dados.Fuso)).DateTime));
}

public sealed record ItemAgendaPessoal(Guid ItemAgendaId, string Titulo, string Anotacao, DateOnly? DataInicial,
    TimeOnly? Horario, string? Fuso, string Repeticao, Guid Serie, DateTimeOffset AlteradoEm, byte[] Versao);

public sealed record OcorrenciaVistaAgenda(Guid ItemAgendaId, DateOnly Dia, DateTimeOffset VistoEm);

public sealed record ListaAgendaPessoal(IReadOnlyList<ItemAgendaPessoal> Itens, IReadOnlyList<OcorrenciaVistaAgenda> Vistas);

public sealed record DadosItemAgenda(string Titulo, string Anotacao, DateOnly? DataInicial, TimeOnly? Horario,
    string? Fuso, string Repeticao);

public enum ResultadoAgenda { Sucesso, NaoEncontrado, Conflito, Limite, DataInvalida }

public sealed record GravacaoAgenda(ResultadoAgenda Resultado, ItemAgendaPessoal? Item = null);
