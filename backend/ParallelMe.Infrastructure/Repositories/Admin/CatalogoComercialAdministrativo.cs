using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Admin.StatusCatalogoComercial;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class CatalogoComercialAdministrativo(ParallelMeDbContext db) : ICatalogoComercialAdministrativo
{
    private const string Consultar = "COMERCIAL.CONSULTAR_CATALOGO";
    private const string Gerir = "COMERCIAL.GERIR_CATALOGO";
    private const int TamanhoPagina = 30;

    private IQueryable<int> Permissao(Guid operador, string codigo) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {codigo})
        """);

    private IQueryable<PlanoAdministrativo> Planos() => db.Database.SqlQueryRaw<PlanoAdministrativo>("""
        SELECT PlanoId, CodigoPlano, Nome, Descricao, ValorMensal, Moeda, QuantidadeVidasIncluidas, Ativo,
            DisponivelParaVenda, OrdemExibicao, VersaoCatalogo FROM assinaturas.Planos
        """);

    private IQueryable<PacoteCreditoAdministrativo> Creditos() => db.Database.SqlQueryRaw<PacoteCreditoAdministrativo>("""
        SELECT PacoteCreditoId, Nome, Descricao, QuantidadeCreditos, Valor, Moeda, Ativo, VersaoCatalogo
        FROM ia.PacotesCreditos
        """);

    private IQueryable<PacoteEspacoAdministrativo> Espaco() => db.Database.SqlQueryRaw<PacoteEspacoAdministrativo>("""
        SELECT PacoteEspacoId, Codigo, Nome, Descricao, EspacoBytes, ValorMensal, Ativo, DisponivelParaVenda, VersaoCatalogo
        FROM armazenamento.PacotesEspaco
        """);

    public Task<ResultadoCatalogo<IReadOnlyList<PlanoAdministrativo>>> PlanosAsync(Guid operador, CancellationToken ct)
        => ListarAsync(operador, Planos().OrderBy(p => p.OrdemExibicao).ThenBy(p => p.CodigoPlano), ct);

    public async Task<ResultadoCatalogo<PlanoAdministrativo>> PlanoAsync(Guid operador, Guid id, CancellationToken ct)
    {
        var permitido = Permissao(operador, Consultar);
        if (!await permitido.AnyAsync(ct))
            return new(Proibido);

        var plano = await Planos().SingleOrDefaultAsync(p => p.PlanoId == id && permitido.Any(), ct);
        return plano is null ? new(NaoEncontrado) : new(Sucesso, plano);
    }

    public Task<ResultadoCatalogo<IReadOnlyList<PacoteCreditoAdministrativo>>> CreditosAsync(
        Guid operador, Guid? id, int pagina, CancellationToken ct)
        => ListarAsync(operador, Creditos().Where(p => id == null || p.PacoteCreditoId == id)
            .OrderBy(p => p.Nome).ThenBy(p => p.PacoteCreditoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina), ct);

    public Task<ResultadoCatalogo<IReadOnlyList<PacoteEspacoAdministrativo>>> EspacoAsync(
        Guid operador, int? id, int pagina, CancellationToken ct)
        => ListarAsync(operador, Espaco().Where(p => id == null || p.PacoteEspacoId == id)
            .OrderBy(p => p.Codigo).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina), ct);

    private async Task<ResultadoCatalogo<IReadOnlyList<T>>> ListarAsync<T>(
        Guid operador, IQueryable<T> consulta, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await Permissao(operador, Consultar).AnyAsync(ct))
            return new(Proibido);

        var itens = await consulta.ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, itens);
    }

    public Task<ResultadoCatalogo<PlanoAdministrativo>> EditarPlanoAsync(Guid operador, Guid id,
        EditarPlanoComercial dados, CancellationToken ct)
        => GravarAsync<PlanoAdministrativo>(operador, async () =>
        {
            var atual = await Planos().SingleOrDefaultAsync(p => p.PlanoId == id, ct);
            if (atual is null)
                return new(NaoEncontrado);
            if (!VersaoIgual(atual.VersaoCatalogo, dados.VersaoCatalogo))
                return new(Conflito);

            var nome = dados.Nome.Trim();
            var descricao = dados.Descricao?.Trim();
            if (nome.Length == 0 || dados.OrdemExibicao is not short ordem ||
                (dados.ValorMensal is decimal valor && !ValorValido(valor)))
                return new(Invalido);
            if (atual.DisponivelParaVenda && dados.ValorMensal is null)
                return new(Conflito);
            if (atual.Nome == nome && atual.Descricao == descricao && atual.ValorMensal == dados.ValorMensal &&
                atual.OrdemExibicao == ordem)
                return new(Sucesso, atual);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Planos SET Nome = {nome}, Descricao = {descricao}, ValorMensal = {dados.ValorMensal},
                    OrdemExibicao = {ordem}, DataAlteracao = SYSUTCDATETIME() WHERE PlanoId = {id}
                """, ct);
            var novo = await Planos().SingleAsync(p => p.PlanoId == id, ct);
            await AuditarAsync(operador, "EDITAR_PLANO", "PLANO", id.ToString("D"), atual, novo, ct);
            return new(Sucesso, novo);
        }, ct);

    public Task<ResultadoCatalogo<PlanoAdministrativo>> AlterarVendaAsync(Guid operador, Guid id,
        AlterarVendaPlano dados, CancellationToken ct)
        => GravarAsync<PlanoAdministrativo>(operador, async () =>
        {
            var atual = await Planos().SingleOrDefaultAsync(p => p.PlanoId == id, ct);
            if (atual is null)
                return new(NaoEncontrado);
            if (!VersaoIgual(atual.VersaoCatalogo, dados.VersaoCatalogo))
                return new(Conflito);
            if (dados.DisponivelParaVenda is not bool publicar)
                return new(Invalido);
            if (publicar && (!atual.Ativo || atual.ValorMensal is null || atual.Moeda != "BRL"))
                return new(Conflito);
            if (atual.DisponivelParaVenda == publicar)
                return new(Sucesso, atual);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Planos SET DisponivelParaVenda = {publicar}, DataAlteracao = SYSUTCDATETIME()
                WHERE PlanoId = {id}
                """, ct);
            var novo = await Planos().SingleAsync(p => p.PlanoId == id, ct);
            await AuditarAsync(operador, "ALTERAR_VENDA_PLANO", "PLANO", id.ToString("D"), atual, novo, ct);
            return new(Sucesso, novo);
        }, ct);

    public Task<ResultadoCatalogo<PacoteCreditoAdministrativo>> SalvarCreditosAsync(Guid operador, Guid? id,
        DadosPacoteCredito dados, CancellationToken ct)
        => GravarAsync<PacoteCreditoAdministrativo>(operador, async () =>
        {
            var nome = dados.Nome.Trim();
            var descricao = dados.Descricao?.Trim();
            if (nome.Length == 0 || dados.QuantidadeCreditos is not > 0 ||
                dados.Valor is not decimal valor || !ValorValido(valor) || dados.Ativo is not bool ativo ||
                (ativo && valor == 0) || (id.HasValue && dados.VersaoCatalogo is null))
                return new(Invalido);
            var quantidade = dados.QuantidadeCreditos.Value;

            PacoteCreditoAdministrativo? atual = null;
            var pacoteId = id ?? Guid.NewGuid();
            if (id.HasValue)
            {
                atual = await Creditos().SingleOrDefaultAsync(p => p.PacoteCreditoId == pacoteId, ct);
                if (atual is null)
                    return new(NaoEncontrado);
                if (!VersaoIgual(atual.VersaoCatalogo, dados.VersaoCatalogo))
                    return new(Conflito);
                if (ativo && atual.Moeda != "BRL")
                    return new(Conflito);
                if (atual.Nome == nome && atual.Descricao == descricao && atual.QuantidadeCreditos == quantidade &&
                    atual.Valor == valor && atual.Ativo == ativo)
                    return new(Sucesso, atual);

                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE ia.PacotesCreditos SET Nome = {nome}, Descricao = {descricao}, QuantidadeCreditos = {quantidade},
                        Valor = {valor}, Ativo = {ativo}, DataAlteracao = SYSUTCDATETIME()
                    WHERE PacoteCreditoId = {pacoteId}
                    """, ct);
            }
            else
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT ia.PacotesCreditos (PacoteCreditoId, Nome, Descricao, QuantidadeCreditos, Valor, Moeda, Ativo)
                    VALUES ({pacoteId}, {nome}, {descricao}, {quantidade}, {valor}, 'BRL', {ativo})
                    """, ct);
            }

            var novo = await Creditos().SingleAsync(p => p.PacoteCreditoId == pacoteId, ct);
            await AuditarAsync(operador, atual is null ? "CRIAR_PACOTE_CREDITOS" : "EDITAR_PACOTE_CREDITOS",
                "PACOTE_CREDITOS", pacoteId.ToString("D"), atual, novo, ct);
            return new(Sucesso, novo);
        }, ct);

    public Task<ResultadoCatalogo<PacoteEspacoAdministrativo>> CriarEspacoAsync(Guid operador,
        CriarPacoteEspaco dados, CancellationToken ct)
        => GravarAsync<PacoteEspacoAdministrativo>(operador, async () =>
        {
            var codigo = dados.Codigo.ToUpperInvariant();
            var nome = dados.Nome.Trim();
            if (nome.Length == 0 || dados.EspacoBytes is not > 0 ||
                !OfertaEspacoValida(dados.ValorMensal, dados.Ativo, dados.DisponivelParaVenda))
                return new(Invalido);
            if (await Espaco().AnyAsync(p => p.Codigo == codigo, ct))
                return new(Conflito);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT armazenamento.PacotesEspaco (Codigo, Nome, Descricao, EspacoBytes, ValorMensal, Ativo, DisponivelParaVenda)
                VALUES ({codigo}, {nome}, {dados.Descricao?.Trim()}, {dados.EspacoBytes}, {dados.ValorMensal},
                    {dados.Ativo}, {dados.DisponivelParaVenda})
                """, ct);
            var novo = await Espaco().SingleAsync(p => p.Codigo == codigo, ct);
            await AuditarAsync(operador, "CRIAR_PACOTE_ESPACO", "PACOTE_ESPACO",
                novo.PacoteEspacoId.ToString(CultureInfo.InvariantCulture), null, novo, ct);
            return new(Sucesso, novo);
        }, ct);

    public Task<ResultadoCatalogo<PacoteEspacoAdministrativo>> EditarEspacoAsync(Guid operador, int id,
        EditarPacoteEspaco dados, CancellationToken ct)
        => GravarAsync<PacoteEspacoAdministrativo>(operador, async () =>
        {
            var atual = await Espaco().SingleOrDefaultAsync(p => p.PacoteEspacoId == id, ct);
            if (atual is null)
                return new(NaoEncontrado);
            if (!VersaoIgual(atual.VersaoCatalogo, dados.VersaoCatalogo))
                return new(Conflito);

            var nome = dados.Nome.Trim();
            var descricao = dados.Descricao?.Trim();
            if (nome.Length == 0 || !OfertaEspacoValida(dados.ValorMensal, dados.Ativo, dados.DisponivelParaVenda))
                return new(Invalido);
            if (atual.Nome == nome && atual.Descricao == descricao && atual.ValorMensal == dados.ValorMensal &&
                atual.Ativo == dados.Ativo && atual.DisponivelParaVenda == dados.DisponivelParaVenda)
                return new(Sucesso, atual);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.PacotesEspaco SET Nome = {nome}, Descricao = {descricao}, ValorMensal = {dados.ValorMensal},
                    Ativo = {dados.Ativo}, DisponivelParaVenda = {dados.DisponivelParaVenda}, DataAlteracao = SYSUTCDATETIME()
                WHERE PacoteEspacoId = {id}
                """, ct);
            var novo = await Espaco().SingleAsync(p => p.PacoteEspacoId == id, ct);
            await AuditarAsync(operador, "EDITAR_PACOTE_ESPACO", "PACOTE_ESPACO",
                id.ToString(CultureInfo.InvariantCulture), atual, novo, ct);
            return new(Sucesso, novo);
        }, ct);

    private async Task<ResultadoCatalogo<T>> GravarAsync<T>(Guid operador,
        Func<Task<ResultadoCatalogo<T>>> gravar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            if (!await Permissao(operador, Gerir).AnyAsync(ct))
                return new(Proibido);
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @resultado int;
                EXEC @resultado = sys.sp_getapplock @Resource = N'ParallelMe.CatalogoComercial',
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                IF @resultado < 0 THROW 51105, N'Catálogo comercial ocupado.', 1;
                """, ct);
            var resultado = await gravar();
            if (resultado.Status == Sucesso)
                await tx.CommitAsync(ct);
            return resultado;
        }
        catch (SqlException ex) when (ex.Number is 1205 or 2601 or 2627 or 51105)
        {
            return new(Conflito);
        }
    }

    private Task AuditarAsync<T>(Guid operador, string acao, string entidade, string id, T? atual, T novo, CancellationToken ct)
        where T : class
    {
        var antes = atual is null ? null : JsonSerializer.Serialize(atual, JsonSerializerOptions.Web);
        var depois = JsonSerializer.Serialize(novo, JsonSerializerOptions.Web);
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                DadosAnteriores, DadosNovos)
            VALUES ({operador}, {acao}, 'COMERCIAL', {entidade}, {id}, {antes}, {depois})
            """, ct);
    }

    private static bool VersaoIgual(byte[] atual, byte[]? enviada)
        => enviada is { Length: 8 } && atual.AsSpan().SequenceEqual(enviada);

    private static bool ValorValido(decimal valor)
        => valor is >= 0 and <= 9_999_999_999.99m && decimal.Round(valor, 2) == valor;

    private static bool OfertaEspacoValida(decimal? valor, bool? ativo, bool? venda)
        => valor is decimal preco && ValorValido(preco) && ativo.HasValue && venda.HasValue &&
            (!venda.Value || ativo.Value);
}
