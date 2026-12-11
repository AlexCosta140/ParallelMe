using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed record DispositivoPush(Guid DispositivoPushId, DateTime RegistradoEm);

public sealed class DispositivosPush(ParallelMeDbContext db,
    ITransportePush transporte, IConfiguration configuracao)
{
    private sealed record Vinculo(Guid DispositivoPushId, Guid UsuarioId, Guid SessaoId, DateTime RegistradoEm, bool Ativo);
    private sealed record Entrega(Guid NotificacaoId, Guid DispositivoPushId, byte Tentativas);
    private sealed record Destino(byte[] TokenCifrado, DateTime RegistradoEm);

    public bool Habilitado => bool.TryParse(configuracao["Push:Habilitado"], out var habilitado) && habilitado;

    public Task<List<DispositivoPush>> ListarAsync(Guid usuario, Guid sessao, CancellationToken ct)
        => db.Database.SqlQuery<DispositivoPush>($"""
            SELECT DispositivoPushId, RegistradoEm FROM notificacoes.DispositivosPush
            WHERE UsuarioId = {usuario} AND SessaoId = {sessao}
            ORDER BY RegistradoEm, DispositivoPushId
            """).ToListAsync(ct);

    public async Task<DispositivoPush?> RegistrarAsync(Guid usuario, Guid sessao, string token, CancellationToken ct)
    {
        if (!Habilitado)
            throw new ParametroSistemaIndisponivelException("O envio de push está desabilitado.");
        var chave = LerChave();
        var hash = HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes(token));

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM seguranca.Sessoes s WITH (UPDLOCK)
            JOIN usuarios.Usuarios u ON u.UsuarioId = s.UsuarioId
            WHERE s.SessaoId = {sessao} AND s.UsuarioId = {usuario} AND s.StatusSessao = 'ATIVA'
                AND s.DataExpiracao > SYSUTCDATETIME() AND u.StatusConta = 2 AND u.EmailConfirmado = 1
            """).AnyAsync(ct))
            return null;

        var vinculo = await db.Database.SqlQuery<Vinculo>($"""
            SELECT d.DispositivoPushId, d.UsuarioId, d.SessaoId, d.RegistradoEm,
                CONVERT(bit, CASE WHEN s.StatusSessao = 'ATIVA' AND s.DataExpiracao > SYSUTCDATETIME() THEN 1 ELSE 0 END) AS Ativo
            FROM notificacoes.DispositivosPush d WITH (UPDLOCK,HOLDLOCK)
            JOIN seguranca.Sessoes s ON s.SessaoId = d.SessaoId WHERE d.HashToken = {hash}
            """).SingleOrDefaultAsync(ct);
        if (vinculo is { Ativo: true } && vinculo.UsuarioId != usuario)
            return null;
        if (vinculo is { Ativo: true } && vinculo.SessaoId == sessao)
            return new(vinculo.DispositivoPushId, vinculo.RegistradoEm);

        if (vinculo is not null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM notificacoes.DispositivosPush WHERE DispositivoPushId = {vinculo.DispositivoPushId}
                """, ct);

        var id = Guid.NewGuid();
        var cifra = ConfirmacaoEmail.Cifrar(chave, id, "push", token);
        var registros = await db.Database.SqlQuery<DispositivoPush>($"""
            INSERT notificacoes.DispositivosPush (DispositivoPushId, UsuarioId, SessaoId, HashToken, TokenCifrado, RegistradoEm)
            OUTPUT inserted.DispositivoPushId, inserted.RegistradoEm
            VALUES ({id}, {usuario}, {sessao}, {hash}, {cifra}, SYSUTCDATETIME())
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return registros.Single();
    }

    public async Task RevogarAsync(Guid usuario, Guid sessao, Guid id, CancellationToken ct)
        => await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM notificacoes.DispositivosPush
            WHERE UsuarioId = {usuario} AND SessaoId = {sessao} AND DispositivoPushId = {id}
            """, ct);

    public async Task ProcessarAsync(CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("""
            DELETE TOP (200) FROM notificacoes.DispositivosPush WHERE SessaoId IN
                (SELECT SessaoId FROM seguranca.Sessoes WHERE DataExpiracao <= SYSUTCDATETIME());
            DELETE TOP (1000) FROM notificacoes.FilaPush WHERE ExpiraEm <= SYSUTCDATETIME();
            INSERT notificacoes.FilaPush (NotificacaoId, DispositivoPushId, Estado, TentarEm, ExpiraEm)
            SELECT TOP (100) d.NotificacaoId, d.DispositivoPushId, 'PENDENTE', SYSUTCDATETIME(), d.ExpiraEm
            FROM notificacoes.DestinosPush d
            WHERE NOT EXISTS (SELECT 1 FROM notificacoes.FilaPush f WITH (UPDLOCK,HOLDLOCK)
                WHERE f.NotificacaoId = d.NotificacaoId AND f.DispositivoPushId = d.DispositivoPushId)
            ORDER BY d.ExpiraEm, d.NotificacaoId, d.DispositivoPushId;
            """, ct);

        var chave = LerChave();
        for (var i = 0; i < 15; i++)
        {
            var entregas = await db.Database.SqlQueryRaw<Entrega>("""
                ;WITH proxima AS (
                    SELECT TOP (1) * FROM notificacoes.FilaPush WITH (UPDLOCK,READPAST,READCOMMITTEDLOCK)
                    WHERE Estado IN ('PENDENTE','PROCESSANDO') AND TentarEm <= SYSUTCDATETIME()
                        AND ExpiraEm > SYSUTCDATETIME()
                    ORDER BY TentarEm, NotificacaoId, DispositivoPushId
                )
                UPDATE proxima SET Estado = 'PROCESSANDO', Tentativas = Tentativas + 1,
                    TentarEm = DATEADD(minute, 2, SYSUTCDATETIME())
                OUTPUT inserted.NotificacaoId, inserted.DispositivoPushId, inserted.Tentativas;
                """).ToListAsync(ct);
            if (entregas.Count == 0)
                break;
            await EntregarAsync(entregas.Single(), chave, ct);
        }
    }

    private byte[] LerChave()
    {
        var chave = new byte[32];
        if (!Convert.TryFromBase64String(configuracao["Push:ChaveCifragem"] ?? "", chave, out var tamanho) ||
            tamanho != chave.Length)
            throw new ParametroSistemaIndisponivelException("A chave de push está indisponível.");
        return chave;
    }

    private async Task EntregarAsync(Entrega entrega, byte[] chave, CancellationToken ct)
    {
        var destino = await db.Database.SqlQuery<Destino>($"""
            SELECT TokenCifrado, RegistradoEm FROM notificacoes.DestinosPush
            WHERE NotificacaoId = {entrega.NotificacaoId} AND DispositivoPushId = {entrega.DispositivoPushId}
            """).SingleOrDefaultAsync(ct);

        var estado = "CANCELADO";
        if (destino is not null && entrega.Tentativas <= 5)
        {
            ResultadoPush resultado;
            try
            {
                var token = EntregaConfirmacaoEmail.Decifrar(chave, entrega.DispositivoPushId, "push", destino.TokenCifrado);
                using var tempo = CancellationTokenSource.CreateLinkedTokenSource(ct);
                tempo.CancelAfter(TimeSpan.FromSeconds(20));
                resultado = await transporte.EnviarAsync(token, entrega.NotificacaoId, tempo.Token);
            }
            catch (CryptographicException) { resultado = ResultadoPush.Falha; }
            catch (HttpRequestException) { resultado = ResultadoPush.TentarNovamente; }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { resultado = ResultadoPush.TentarNovamente; }

            if (resultado == ResultadoPush.TokenInvalido)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM notificacoes.DispositivosPush WHERE DispositivoPushId = {entrega.DispositivoPushId}
                        AND RegistradoEm = {destino.RegistradoEm}
                    """, ct);
                return;
            }

            estado = resultado switch
            {
                ResultadoPush.Enviado => "ENVIADO",
                ResultadoPush.TentarNovamente when entrega.Tentativas < 5 => "PENDENTE",
                _ => "FALHOU"
            };
        }
        else if (destino is not null)
            estado = "FALHOU";

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.FilaPush SET Estado = {estado},
                TentarEm = DATEADD(minute, {1 << entrega.Tentativas}, SYSUTCDATETIME())
            WHERE NotificacaoId = {entrega.NotificacaoId} AND DispositivoPushId = {entrega.DispositivoPushId}
                AND Estado = 'PROCESSANDO' AND Tentativas = {entrega.Tentativas}
            """, ct);
    }
}
