using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class CancelamentoAssinaturaSqlIntegrationTests
{
    [Fact]
    public async Task CancelaNoFimDoPeriodoEConservaVidasDadosESaldoAdicional()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var relogio = new Relogio(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
        var agora = relogio.GetUtcNow().UtcDateTime;
        var inicio = agora.AddDays(-10);
        var fim = agora.AddDays(20);
        var senha = new PasswordHasher().GerarHash("CancelamentoTeste123!abc");
        var email = $"cancelamento-{Guid.NewGuid():N}@parallelme.local";
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        var uid = usuario.UsuarioId;
        var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "A");
        var assinatura = Guid.NewGuid();
        var ciclo = Guid.NewGuid();
        var vida = Guid.NewGuid();
        var checkout = Guid.NewGuid();

        try
        {
            db.AddRange(usuario, new Vida
            {
                VidaId = vida, Nome = "Uma vida preservada", StatusVida = StatusVidaEnum.Ativa, DataCriacao = inicio
            });
            await db.SaveChangesAsync();
            db.AddRange(new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), UsuarioId = uid, VidaId = vida, DataEntrada = inicio,
                Papel = PapelParticipanteVidaEnum.Proprietario
            }, new Assinatura
            {
                AssinaturaId = assinatura, UsuarioId = uid, PlanoId = plano.PlanoId, StatusAssinatura = "ATIVA",
                DataContratacao = inicio, DataInicioVigencia = inicio, DataFimPeriodoAtual = fim,
                ProvedorPagamento = "MERCADO_PAGO", RenovacaoAutomatica = false
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT assinaturas.CiclosAssinatura (CicloAssinaturaId, IdentificadorCiclo, AssinaturaId, PlanoId,
                    NumeroCiclo, DataInicio, DataFim, ValorCobrado, StatusCiclo)
                VALUES ({ciclo}, {ciclo}, {assinatura}, {plano.PlanoId}, 1, {inicio}, {fim}, 25, 'PAGO');

                INSERT ia.CiclosCreditos (UsuarioId, IdentificadorCiclo, CodigoPlano, DataInicio, DataFim,
                    CreditosConcedidos, CreditosRestantes)
                VALUES ({uid}, {ciclo}, 'A', {inicio}, {fim}, 100, 75);
                INSERT ia.SaldosCreditosAdicionais (UsuarioId, CreditosDisponiveis) VALUES ({uid}, 30);

                INSERT armazenamento.CiclosArmazenamento (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo,
                    CotaPlanoBytes, EspacoUtilizadoBytes)
                VALUES ({uid}, {ciclo.ToString("D")}, {inicio}, {fim}, 1024, 20);

                INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, AssinaturaId, TipoOrigem, ChaveIdempotencia,
                    Valor, DataExpiracao, StatusTransacao)
                VALUES ({checkout}, {uid}, {assinatura}, 'ASSINATURA', {checkout.ToString("N")}, 25,
                    {fim.AddMinutes(10)}, 'AGUARDANDO_PAGAMENTO');
                """);

            var servico = new CancelamentoAssinatura(db, relogio);
            Assert.Equal(ResultadoCancelamentoAssinatura.NaoEncontrada,
                (await servico.AlterarAsync(Guid.NewGuid(), true, default)).Resultado);
            Assert.Equal(ResultadoCancelamentoAssinatura.Conflito,
                (await servico.AlterarAsync(uid, true, default)).Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE pagamentos.Transacoes SET DataExpiracao = {agora.AddMinutes(-1)} WHERE TransacaoId = {checkout};
                """);

            var agendada = await servico.AlterarAsync(uid, true, default);
            Assert.Equal(ResultadoCancelamentoAssinatura.Sucesso, agendada.Resultado);
            Assert.Equal(fim, agendada.Assinatura?.DataCancelamentoEfetivo);
            Assert.True((await servico.AlterarAsync(uid, true, default)).Assinatura?.CancelamentoAgendado);
            Assert.False((await servico.AlterarAsync(uid, false, default)).Assinatura?.CancelamentoAgendado);
            Assert.True((await servico.AlterarAsync(uid, true, default)).Assinatura?.CancelamentoAgendado);

            var pendente = new CancelamentoAssinatura.EncerramentoPendente(assinatura, uid);
            Assert.False(await servico.EncerrarAsync(pendente, default));
            Assert.Equal(StatusVidaEnum.Ativa, (await db.Vidas.AsNoTracking().SingleAsync(v => v.VidaId == vida)).StatusVida);
            Assert.NotNull(await new ConsultasComerciais(db, relogio).ArmazenamentoAsync(uid, default));

            relogio.Instante = new DateTimeOffset(fim, TimeSpan.Zero);
            Assert.Contains(await servico.ListarVencidasAsync(default), assinaturaVencida => assinaturaVencida == pendente);
            Assert.True(await servico.EncerrarAsync(pendente, default));
            Assert.False(await servico.EncerrarAsync(pendente, default));

            var encerrada = await db.Assinaturas.AsNoTracking().SingleAsync(a => a.AssinaturaId == assinatura);
            Assert.Equal("CANCELADA", encerrada.StatusAssinatura);
            Assert.Equal(fim, encerrada.DataCancelamentoEfetivo);
            var preservada = await db.Vidas.AsNoTracking().SingleAsync(v => v.VidaId == vida);
            Assert.Equal(StatusVidaEnum.Inativa, preservada.StatusVida);
            Assert.Equal("Uma vida preservada", preservada.Nome);
            var saldo = await new ConsultasComerciais(db, relogio).SaldoCreditosAsync(uid, default);
            Assert.Equal(30, saldo.CreditosAdicionais);
            Assert.Equal(0, saldo.CreditosMensaisRestantes);
            Assert.Equal(4, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM assinaturas.HistoricoAssinaturas WHERE AssinaturaId = {assinatura}
                """).SingleAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE pagamentos.Transacoes WHERE TransacaoId = {checkout};
                DELETE assinaturas.HistoricoAssinaturas WHERE AssinaturaId = {assinatura};
                DELETE assinaturas.CiclosAssinatura WHERE CicloAssinaturaId = {ciclo};
                DELETE assinaturas.Assinaturas WHERE AssinaturaId = {assinatura};
                DELETE armazenamento.CiclosArmazenamento WHERE UsuarioId = {uid};
                DELETE ia.CiclosCreditos WHERE UsuarioId = {uid};
                DELETE ia.SaldosCreditosAdicionais WHERE UsuarioId = {uid};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
                """);
        }
    }

    private sealed class Relogio(DateTimeOffset instante) : TimeProvider
    {
        public DateTimeOffset Instante { get; set; } = instante;
        public override DateTimeOffset GetUtcNow() => Instante;
    }
}
