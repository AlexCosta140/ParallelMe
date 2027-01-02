using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using static ParallelMe.Application.Abstractions.Privacidade.StatusDesidentificacao;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class DesidentificacaoConta(ParallelMeDbContext db, IEncerramentoConta encerramento, IPasswordHasher hasher)
    : IDesidentificacaoConta
{
    private const string Preparar = "PRIVACIDADE.PREPARAR_DESIDENTIFICACAO";
    private const string Revisar = "PRIVACIDADE.REVISAR_DESIDENTIFICACAO";
    private const int TamanhoPagina = 30;

    private IQueryable<int> Permissao(Guid operador, string codigo) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {codigo})
        """);

    private IQueryable<ContaEncerradaParaRevisao> ContasEncerradas() => db.Database.SqlQueryRaw<ContaEncerradaParaRevisao>("""
        SELECT u.UsuarioId, u.DataAlteracao, p.PedidoId, p.Status AS StatusPedido
        FROM usuarios.Usuarios u
        OUTER APPLY (
            SELECT TOP (1) PedidoId, Status FROM privacidade.DesidentificacoesConta
            WHERE UsuarioId = u.UsuarioId AND Status IN ('PENDENTE','APROVADO','APLICADO')
            ORDER BY CriadoEm DESC, PedidoId
        ) p
        WHERE u.StatusConta = 5
        """);

    private IQueryable<PedidoDesidentificacao> Pedidos() => db.Database.SqlQueryRaw<PedidoDesidentificacao>("""
        SELECT PedidoId, UsuarioId, SolicitadoPor, AprovadoPor, Status, CriadoEm, FinalizadoEm
        FROM privacidade.DesidentificacoesConta
        """);

    public Task<ResultadoDesidentificacao<IReadOnlyList<ContaEncerradaParaRevisao>>> ContasAsync(
        Guid operador, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<ContaEncerradaParaRevisao>>(operador, async () =>
        {
            var dados = await ContasEncerradas().Where(c => c.PedidoId == null)
                .OrderByDescending(c => c.DataAlteracao).ThenBy(c => c.UsuarioId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
            return new(Sucesso, dados);
        }, ct);

    public Task<ResultadoDesidentificacao<ProntidaoDesidentificacao>> ProntidaoAsync(Guid operador, Guid usuario,
        CancellationToken ct) => ConsultarAsync<ProntidaoDesidentificacao>(operador, async () =>
        {
            var conta = await ContasEncerradas().SingleOrDefaultAsync(c => c.UsuarioId == usuario, ct);
            if (conta is null)
                return new(NaoEncontrado);

            var (pendencias, atividade) = await AvaliarAsync(usuario, ct);
            return new(Sucesso, new(conta, pendencias, atividade));
        }, ct);

    public async Task<ResultadoDesidentificacao<PedidoDesidentificacao>> CriarAsync(Guid operador, Guid usuario,
        string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Permissao(operador, Preparar).AnyAsync(ct) || operador == usuario)
            return new(Proibido);
        motivo = motivo.Trim();
        if (!MotivoValido(motivo))
            return new(Invalido);
        if (!await BloquearEncerradaAsync(usuario, ct))
            return new(NaoEncontrado);

        var anterior = await Pedidos().SingleOrDefaultAsync(p => p.UsuarioId == usuario &&
            (p.Status == "PENDENTE" || p.Status == "APROVADO" || p.Status == "APLICADO"), ct);
        if (anterior is not null)
            return new(Conflito);
        var (pendencias, atividade) = await AvaliarAsync(usuario, ct);
        if (atividade || !pendencias.PodeEncerrar)
            return new(Conflito);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.DesidentificacoesConta (PedidoId, UsuarioId, SolicitadoPor, Status)
            VALUES ({id}, {usuario}, {operador}, 'PENDENTE');
            """, ct);
        await RegistrarAsync(id, operador, "PENDENTE", motivo, ct);
        var criado = await Pedidos().SingleAsync(p => p.PedidoId == id, ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, criado);
    }

    public Task<ResultadoDesidentificacao<IReadOnlyList<PedidoDesidentificacao>>> PedidosAsync(Guid operador,
        string? status, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<PedidoDesidentificacao>>(operador, async () =>
        {
            var dados = await Pedidos().Where(p => status == null || p.Status == status)
                .OrderByDescending(p => p.CriadoEm).ThenByDescending(p => p.PedidoId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
            return new(Sucesso, dados);
        }, ct);

    public Task<ResultadoDesidentificacao<PedidoDesidentificacao>> ObterAsync(Guid operador, Guid id, CancellationToken ct)
        => ConsultarAsync<PedidoDesidentificacao>(operador, async () =>
        {
            var pedido = await Pedidos().SingleOrDefaultAsync(p => p.PedidoId == id, ct);
            return pedido is null ? new(NaoEncontrado) : new(Sucesso, pedido);
        }, ct);

    public Task<ResultadoDesidentificacao<IReadOnlyList<EventoDesidentificacao>>> HistoricoAsync(
        Guid operador, Guid id, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<EventoDesidentificacao>>(operador, async () =>
        {
            if (!await Pedidos().AnyAsync(p => p.PedidoId == id, ct))
                return new(NaoEncontrado);
            var dados = await db.Database.SqlQuery<EventoDesidentificacao>($"""
                SELECT EventoId, OperadorId, Acao, Motivo, DataEvento
                FROM privacidade.EventosDesidentificacaoConta WHERE PedidoId = {id}
                ORDER BY EventoId OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
                """).ToListAsync(ct);
            return new(Sucesso, dados);
        }, ct);

    public async Task<ResultadoDesidentificacao<PedidoDesidentificacao>> DecidirAsync(
        Guid operador, Guid id, DecisaoDesidentificacao decisao, string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var revisor = await Permissao(operador, Revisar).AnyAsync(ct);
        var cancelando = decisao == DecisaoDesidentificacao.Cancelar;
        if (!revisor && (!cancelando || !await Permissao(operador, Preparar).AnyAsync(ct)))
            return new(Proibido);

        motivo = motivo.Trim();
        if (!MotivoValido(motivo))
            return new(Invalido);
        var pedido = await BloquearPedidoAsync(id, ct);
        if (pedido is null)
            return new(NaoEncontrado);
        if (pedido.UsuarioId == operador || (!cancelando && pedido.SolicitadoPor == operador) ||
            (cancelando && !revisor && pedido.SolicitadoPor != operador))
            return new(Proibido);
        if (pedido.Status != "PENDENTE" && !(cancelando && pedido.Status == "APROVADO"))
            return new(Conflito);

        var destino = decisao switch
        {
            DecisaoDesidentificacao.Aprovar => "APROVADO",
            DecisaoDesidentificacao.Rejeitar => "REJEITADO",
            DecisaoDesidentificacao.Cancelar => "CANCELADO",
            _ => throw new ArgumentOutOfRangeException(nameof(decisao))
        };
        await AlterarEstadoAsync(id, operador, destino, motivo, ct);
        var atual = await Pedidos().SingleAsync(p => p.PedidoId == id, ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, atual);
    }

    public async Task<ResultadoDesidentificacao<PedidoDesidentificacao>> AplicarAsync(Guid operador, Guid sessao,
        Guid id, string senha, string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Permissao(operador, Revisar).AnyAsync(ct))
            return new(Proibido);
        motivo = motivo.Trim();
        if (!MotivoValido(motivo))
            return new(Invalido);
        if (await ReautenticacaoConta.VerificarAsync(db, hasher, operador, sessao, senha, ct) is null)
            return new(Proibido);

        var pedido = await BloquearPedidoAsync(id, ct);
        if (pedido is null)
            return new(NaoEncontrado);
        if (pedido.SolicitadoPor == operador || pedido.UsuarioId == operador)
            return new(Proibido);
        if (pedido.Status != "APROVADO")
            return new(Conflito);
        if (pedido.AprovadoPor != operador)
            return new(Proibido);
        if (!await BloquearEncerradaAsync(pedido.UsuarioId, ct))
            return new(Conflito);

        var (pendencias, atividade) = await AvaliarAsync(pedido.UsuarioId, ct);
        if (atividade || !pendencias.PodeEncerrar)
            return new(Conflito);

        await RemoverIdentificadoresAsync(pedido.UsuarioId, ct);
        await AlterarEstadoAsync(id, operador, "APLICADO", motivo, ct);
        var atual = await Pedidos().SingleAsync(p => p.PedidoId == id, ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, atual);
    }

    private async Task<ResultadoDesidentificacao<T>> ConsultarAsync<T>(
        Guid operador, Func<Task<ResultadoDesidentificacao<T>>> consultar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await Permissao(operador, Preparar).AnyAsync(ct) && !await Permissao(operador, Revisar).AnyAsync(ct))
            return new(Proibido);

        var resultado = await consultar();
        await tx.CommitAsync(ct);
        return resultado;
    }

    private async Task<(ResumoEncerramentoConta Pendencias, bool Atividade)> AvaliarAsync(Guid usuario, CancellationToken ct)
    {
        var pendencias = await encerramento.AvaliarAsync(usuario, ct);
        var atividade = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value]
            WHERE EXISTS (SELECT 1 FROM seguranca.Sessoes WHERE UsuarioId = {usuario}
                AND StatusSessao = 'ATIVA' AND DataExpiracao > SYSUTCDATETIME())
            OR EXISTS (SELECT 1 FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario}
                AND StatusProcessamento = 'PROCESSANDO' AND DataLimiteProcessamento > SYSUTCDATETIME())
            """).AnyAsync(ct);
        return (pendencias, atividade);
    }

    private Task<bool> BloquearEncerradaAsync(Guid usuario, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = {usuario} AND StatusConta = 5
            """).AnyAsync(ct);

    private Task<PedidoDesidentificacao?> BloquearPedidoAsync(Guid id, CancellationToken ct)
        => db.Database.SqlQuery<PedidoDesidentificacao>($"""
            SELECT PedidoId, UsuarioId, SolicitadoPor, AprovadoPor, Status, CriadoEm, FinalizadoEm
            FROM privacidade.DesidentificacoesConta WITH (UPDLOCK,HOLDLOCK) WHERE PedidoId = {id}
            """).SingleOrDefaultAsync(ct);

    private async Task AlterarEstadoAsync(Guid id, Guid operador, string estado, string motivo, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.DesidentificacoesConta SET Status = {estado},
                AprovadoPor = CASE WHEN {estado} = 'APROVADO' THEN {operador} ELSE AprovadoPor END,
                FinalizadoEm = CASE WHEN {estado} IN ('CANCELADO','REJEITADO','APLICADO') THEN SYSUTCDATETIME() ELSE NULL END
            WHERE PedidoId = {id};
            """, ct);
        await RegistrarAsync(id, operador, estado, motivo, ct);
    }

    private Task RegistrarAsync(Guid id, Guid operador, string estado, string motivo, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.EventosDesidentificacaoConta (PedidoId, OperadorId, Acao, Motivo)
            VALUES ({id}, {operador}, {estado}, {motivo});
            """, ct);

    private static bool MotivoValido(string motivo) => motivo.Length is > 0 and <= 500;

    private Task RemoverIdentificadoresAsync(Guid usuario, CancellationToken ct)
    {
        var enderecoSubstituto = $"{Guid.NewGuid():N}@conta-encerrada.invalid";
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE u SET Nome = N'Conta', Sobrenome = N'Encerrada', Email = {enderecoSubstituto},
                EmailNormalizado = {enderecoSubstituto.ToUpperInvariant()}, EmailConfirmado = 0,
                DataConfirmacaoEmail = NULL, FotoPerfilUrl = NULL, DataNascimento = CONVERT(date, '19000101'),
                DataUltimoAcesso = NULL, FalhasLoginConsecutivas = 0, BloqueadoAte = NULL, DataAlteracao = SYSUTCDATETIME()
            FROM usuarios.Usuarios u WHERE u.UsuarioId = {usuario};

            IF OBJECT_ID(N'usuarios.ItensAgendaPessoal', N'U') IS NOT NULL
                DELETE usuarios.ItensAgendaPessoal WHERE UsuarioId = {usuario};

            DELETE usuarios.FotosPerfil WHERE UsuarioId = {usuario};
            DELETE notificacoes.DispositivosPush WHERE UsuarioId = {usuario};
            DELETE usuarios.IdentidadesExternas WHERE UsuarioId = {usuario};
            DELETE usuarios.ConfirmacoesEmail WHERE UsuarioId = {usuario};
            DELETE usuarios.HistoricoSenhas WHERE UsuarioId = {usuario};
            DELETE usuarios.Credenciais WHERE UsuarioId = {usuario};
            DELETE usuarios.DispositivosConfiaveis WHERE UsuarioId = {usuario};
            DELETE seguranca.CodigosRecuperacao WHERE UsuarioId = {usuario};
            DELETE seguranca.DispositivosConfiaveis WHERE UsuarioId = {usuario};
            DELETE seguranca.MetodosAutenticacao WHERE UsuarioId = {usuario};

            UPDATE seguranca.Dispositivos SET IdentificadorDispositivoHash = NULL, NomeDispositivo = NULL,
                SistemaOperacional = NULL, Navegador = NULL, AplicativoVersao = NULL,
                Revogado = 1, DataRevogacao = COALESCE(DataRevogacao, SYSUTCDATETIME()) WHERE UsuarioId = {usuario};
            UPDATE seguranca.Sessoes SET EnderecoIP = NULL, UserAgent = NULL, DispositivoId = NULL WHERE UsuarioId = {usuario};
            UPDATE usuarios.Sessoes SET EnderecoIP = NULL, UserAgent = NULL, NomeDispositivo = NULL,
                SistemaOperacional = NULL, Navegador = NULL, VersaoAplicativo = NULL, DispositivoConfiavel = 0
                WHERE UsuarioId = {usuario};
            UPDATE usuarios.TentativasAutenticacao SET EmailInformadoNormalizado = NULL, EnderecoIP = NULL,
                UserAgent = NULL, IdentificadorDispositivoHash = NULL WHERE UsuarioId = {usuario};
            UPDATE usuarios.HistoricoSeguranca SET EnderecoIP = NULL, UserAgent = NULL WHERE UsuarioId = {usuario};
            UPDATE seguranca.EventosSeguranca SET EnderecoIP = NULL, UserAgent = NULL WHERE UsuarioId = {usuario};
            UPDATE usuarios.ConfirmacoesSeguranca SET EnderecoIP = NULL, CodigoHash = NULL WHERE UsuarioId = {usuario};
            UPDATE seguranca.ConfirmacoesOperacoes SET HashDesafio = NULL WHERE UsuarioId = {usuario};

            UPDATE notificacoes.EmailOutbox SET DestinoCifrado = 0x, AssuntoCifrado = 0x, CorpoCifrado = 0x,
                CodigoUltimaFalha = NULL, MensagemUltimaFalha = NULL,
                StatusProcessamento = CASE WHEN StatusProcessamento IN ('PENDENTE','PROCESSANDO') THEN 'CANCELADO'
                    ELSE StatusProcessamento END, DataAlteracao = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario};
            """, ct);
    }
}
