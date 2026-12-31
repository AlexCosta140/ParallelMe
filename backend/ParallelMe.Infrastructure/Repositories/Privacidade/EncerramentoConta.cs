using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Application.Abstractions.Privacidade.StatusEncerramentoConta;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class EncerramentoConta(ParallelMeDbContext db, IPasswordHasher hasher, IAutenticacaoRepository autenticacao)
    : IEncerramentoConta
{
    private const int TamanhoPagina = 30;

    private IQueryable<PedidoEncerramentoConta> Pedidos(Guid usuario)
        => db.Database.SqlQuery<PedidoEncerramentoConta>($"""
            SELECT EncerramentoId, Status, CriadoEm, FinalizadoEm
            FROM privacidade.EncerramentosConta WHERE UsuarioId = {usuario}
            """);

    private IQueryable<VidaDoTitular> VidasPendentes(Guid usuario)
        => db.Database.SqlQuery<VidaDoTitular>($"""
            SELECT v.VidaId, v.Nome, v.StatusVida, v.ExclusaoDefinitivaPrevistaEm
            FROM vidas.Participantes p JOIN vidas.Vidas v ON v.VidaId = p.VidaId
            WHERE p.UsuarioId = {usuario} AND p.Papel = 1 AND p.StatusParticipacao = 1 AND v.StatusVida IN (1, 2, 3)
            """);

    public async Task<ResumoEncerramentoConta> AvaliarAsync(Guid usuario, CancellationToken ct)
    {
        var vidas = await VidasPendentes(usuario).CountAsync(ct);
        var financeiro = await FinanceiroAsync(usuario, ct);
        var administrador = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM admin.Administradores
            WHERE UsuarioId = {usuario} AND Ativo = 1 AND DataRevogacao IS NULL
            """).AnyAsync(ct);
        return new(vidas, financeiro, administrador);
    }

    public async Task<PedidoEncerramentoConta?> SolicitarAsync(Guid usuario, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return null;

        var existente = await Pedidos(usuario).SingleOrDefaultAsync(p => p.Status == "PENDENTE", ct);
        if (existente is not null)
            return existente;

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.EncerramentosConta (EncerramentoId, UsuarioId, Status)
            VALUES ({id}, {usuario}, 'PENDENTE');
            """, ct);
        await RegistrarAsync(id, "SOLICITADO", ct);
        var pedido = await Pedidos(usuario).SingleAsync(p => p.EncerramentoId == id, ct);
        await tx.CommitAsync(ct);
        return pedido;
    }

    public async Task<IReadOnlyList<PedidoEncerramentoConta>> ListarAsync(Guid usuario, int pagina, CancellationToken ct)
        => await Pedidos(usuario).OrderByDescending(p => p.CriadoEm).ThenByDescending(p => p.EncerramentoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<PedidoEncerramentoConta?> ObterAsync(Guid usuario, Guid id, CancellationToken ct)
        => Pedidos(usuario).SingleOrDefaultAsync(p => p.EncerramentoId == id, ct);

    public async Task<StatusEncerramentoConta> CancelarAsync(Guid usuario, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return Proibido;

        var pedido = await ObterAsync(usuario, id, ct);
        if (pedido is null)
            return NaoEncontrado;
        if (pedido.Status == "CANCELADO")
            return Sucesso;
        if (pedido.Status != "PENDENTE")
            return Conflito;

        await FinalizarAsync(id, "CANCELADO", ct);
        await tx.CommitAsync(ct);
        return Sucesso;
    }

    public async Task<IReadOnlyList<VidaDoTitular>> VidasPendentesAsync(Guid usuario, int pagina, CancellationToken ct)
        => await VidasPendentes(usuario).OrderBy(v => v.Nome).ThenBy(v => v.VidaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<PendenciasFinanceirasConta> FinanceiroAsync(Guid usuario, CancellationToken ct)
        => db.Database.SqlQuery<PendenciasFinanceirasConta>($"""
            SELECT
                (SELECT COUNT(*) FROM assinaturas.Assinaturas WHERE UsuarioId = {usuario}
                    AND StatusAssinatura IN ('PENDENTE','ATIVA','EM_ATRASO','SUSPENSA')) AS Assinaturas,
                (SELECT COUNT(*) FROM assinaturas.AssinaturasVidasAdicionais v
                    JOIN assinaturas.Assinaturas a ON a.AssinaturaId = v.AssinaturaId
                    WHERE a.UsuarioId = {usuario} AND v.StatusAdicional IN ('PENDENTE','ATIVA','CANCELAMENTO_AGENDADO','SUSPENSA')) AS VidasAdicionais,
                (SELECT COUNT(*) FROM armazenamento.AssinaturasEspaco WHERE UsuarioId = {usuario}
                    AND StatusAssinatura IN ('PENDENTE','ATIVA','CANCELAMENTO_AGENDADO','SUSPENSA')) AS PacotesEspaco,
                (SELECT COUNT(*) FROM pagamentos.Transacoes t WHERE t.UsuarioId = {usuario}
                    AND ((t.StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO','EM_PROCESSAMENTO','AUTORIZADA')
                        AND ((t.TipoOrigem <> 'ARMAZENAMENTO' AND NOT EXISTS (SELECT 1 FROM assinaturas.ComprasVagasWeb v
                            WHERE v.TransacaoId = t.TransacaoId)) OR t.DataExpiracao > SYSUTCDATETIME()))
                    OR EXISTS (SELECT 1 FROM armazenamento.ComprasEspacoWeb c WHERE c.TransacaoId = t.TransacaoId
                        AND c.Estado = 'SEM_COTA')
                    OR EXISTS (SELECT 1 FROM assinaturas.ComprasVagasWeb v WHERE v.TransacaoId = t.TransacaoId
                        AND v.Estado = 'SEM_VAGAS'))) AS Pagamentos,
                (SELECT COUNT(*) FROM pagamentos.Reembolsos r JOIN pagamentos.Transacoes p ON p.TransacaoId = r.TransacaoId
                    WHERE p.UsuarioId = {usuario} AND r.StatusReembolso IN ('SOLICITADO','PROCESSANDO')) AS Estornos
            """).SingleAsync(ct);

    public async Task<IReadOnlyList<EventoEncerramentoConta>?> HistoricoAsync(Guid usuario, Guid id, CancellationToken ct)
    {
        if (!await Pedidos(usuario).AnyAsync(p => p.EncerramentoId == id, ct))
            return null;

        return await db.Database.SqlQuery<EventoEncerramentoConta>($"""
            SELECT e.EventoId, e.Acao, e.DataEvento
            FROM privacidade.EventosEncerramentoConta e
            JOIN privacidade.EncerramentosConta p ON p.EncerramentoId = e.EncerramentoId
            WHERE p.EncerramentoId = {id} AND p.UsuarioId = {usuario}
            ORDER BY e.EventoId
            """).ToListAsync(ct);
    }

    public async Task<ResultadoEncerramentoConta> ConfirmarAsync(Guid usuario, Guid sessao, Guid id, string senha,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await ReautenticacaoConta.VerificarAsync(db, hasher, usuario, sessao, senha, ct) is null)
            return new(Proibido);

        var pedido = await ObterAsync(usuario, id, ct);
        if (pedido is null)
            return new(NaoEncontrado);
        if (pedido.Status != "PENDENTE")
            return new(Conflito);
        var pendencias = await AvaliarAsync(usuario, ct);
        if (!pendencias.PodeEncerrar)
            return new(Conflito, pendencias);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @agora datetime2(3) = SYSUTCDATETIME();

            UPDATE usuarios.Usuarios SET StatusConta = 5, DataAlteracao = @agora WHERE UsuarioId = {usuario};

            UPDATE usuarios.ConfirmacoesEmail SET Cancelada = 1
            WHERE UsuarioId = {usuario} AND Cancelada = 0 AND DataUtilizacao IS NULL;

            UPDATE seguranca.TokensRecuperacaoSenha SET DataRevogacao = @agora, MotivoRevogacao = 'ENCERRAMENTO_CONTA'
            WHERE UsuarioId = {usuario} AND DataRevogacao IS NULL AND DataUtilizacao IS NULL;

            DELETE seguranca.CodigosRecuperacao WHERE UsuarioId = {usuario};
            DELETE seguranca.DesafiosIdentidadeExterna WHERE UsuarioId = {usuario};
            DELETE seguranca.MetodosAutenticacao WHERE UsuarioId = {usuario} AND TipoMetodo = 'TOTP';

            UPDATE privacidade.ExportacoesDadosPessoais SET RevogadaEm = @agora
            WHERE UsuarioId = {usuario} AND RevogadaEm IS NULL AND ExpiraEm > @agora;
            """, ct);

        await autenticacao.EncerrarTodasSessoesAsync(usuario, "ENCERRAMENTO_CONTA", ct);
        await FinalizarAsync(id, "CONCLUIDO", ct);
        await tx.CommitAsync(ct);
        return new(Sucesso);
    }

    public async Task<IReadOnlyList<PedidoEncerramentoAdministrativo>?> ListarAdministrativoAsync(
        Guid operador, string? status, int pagina, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, 'PRIVACIDADE.ATENDER_SOLICITACOES')
            """).AnyAsync(ct))
            return null;

        var itens = await db.Database.SqlQuery<PedidoEncerramentoAdministrativo>($"""
            SELECT EncerramentoId, UsuarioId, Status, CriadoEm, FinalizadoEm
            FROM privacidade.EncerramentosConta WHERE {status} IS NULL OR Status = {status}
            ORDER BY CriadoEm DESC, EncerramentoId DESC
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return itens;
    }

    private async Task FinalizarAsync(Guid id, string status, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.EncerramentosConta SET Status = {status}, FinalizadoEm = SYSUTCDATETIME()
            WHERE EncerramentoId = {id};
            """, ct);
        await RegistrarAsync(id, status, ct);
    }

    private Task RegistrarAsync(Guid id, string acao, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.EventosEncerramentoConta (EncerramentoId, Acao)
            VALUES ({id}, {acao});
            """, ct);
}
