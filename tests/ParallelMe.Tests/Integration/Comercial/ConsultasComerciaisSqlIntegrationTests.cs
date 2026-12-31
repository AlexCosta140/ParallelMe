using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class ConsultasComerciaisSqlIntegrationTests
{
    [Fact]
    public async Task ConsultaCatalogoCiclosEExtratosRespeitandoVigenciaEProprietario()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        await using var tx = await db.Database.BeginTransactionAsync();
        var agora = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var inicio = agora.UtcDateTime.AddDays(-5);
        var fim = agora.UtcDateTime.AddDays(25);
        var expirado = agora.UtcDateTime.AddDays(-40);
        var vencimento = agora.UtcDateTime.AddDays(-10);
        var futuro = agora.UtcDateTime.AddDays(45);
        var repo = new ConsultasComerciais(db, new RelogioFixo(agora));
        var titular = CriarUsuario();
        var outraConta = CriarUsuario();
        db.Usuarios.AddRange(titular, outraConta);
        var plano = await db.Planos.SingleAsync(p => p.CodigoPlano == "A");
        plano.Ativo = true;
        plano.DisponivelParaVenda = true;
        plano.ValorMensal = 0;
        var assinatura = new Assinatura
        {
            AssinaturaId = Guid.NewGuid(), UsuarioId = titular.UsuarioId, PlanoId = plano.PlanoId,
            StatusAssinatura = "ATIVA", DataContratacao = inicio, DataInicioVigencia = inicio,
            DataFimPeriodoAtual = fim
        };
        db.Assinaturas.Add(assinatura);
        await db.SaveChangesAsync();

        var ciclo = Guid.NewGuid();
        var pagamento = Guid.NewGuid();
        var operacao = Guid.NewGuid();
        var pacote = Guid.NewGuid();
        var inativo = Guid.NewGuid();
        var provedor = Guid.NewGuid();
        var modelo = Guid.NewGuid();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.FranquiasCreditosPlano SET Ativa = 0 WHERE CodigoPlano = 'A';
            INSERT ia.FranquiasCreditosPlano (CodigoPlano, QuantidadeCreditos, DataInicioVigencia, DataFimVigencia)
            VALUES ('A', 100, {inicio}, {fim}), ('A', 999, {fim}, {futuro});
            INSERT ia.PacotesCreditos (PacoteCreditoId, Nome, QuantidadeCreditos, Valor, Ativo)
            VALUES ({pacote}, N'Pacote disponível', 10, 5.00, 1), ({inativo}, N'Pacote inativo', 20, 10.00, 0);

            INSERT ia.CiclosCreditos (CicloCreditoId, UsuarioId, IdentificadorCiclo, CodigoPlano, DataInicio,
                DataFim, CreditosConcedidos, CreditosRestantes)
            VALUES ({ciclo}, {titular.UsuarioId}, NEWID(), 'A', {inicio}, {fim}, 100, 75),
                (NEWID(), {titular.UsuarioId}, NEWID(), 'A', {expirado}, {vencimento}, 900, 900);
            INSERT ia.SaldosCreditosAdicionais (UsuarioId, CreditosDisponiveis) VALUES ({titular.UsuarioId}, 15);

            INSERT ia.Provedores (ProvedorId, Codigo, Nome) VALUES ({provedor}, {provedor.ToString("N")}, N'Teste');
            INSERT ia.Modelos (ModeloId, ProvedorId, CodigoModelo, NomeExibicao)
            VALUES ({modelo}, {provedor}, N'teste', N'Modelo de teste');
            INSERT ia.Consumo (OperacaoId, UsuarioId, CicloCreditoId, FuncaoId, ModeloId,
                VersaoConfiguracao, StatusConsumo, CreditosReservados, CreditosConsumidos)
            SELECT TOP (1) {operacao}, {titular.UsuarioId}, {ciclo}, FuncaoId, {modelo}, 1, 'CONFIRMADO', 25, 25
            FROM ia.Funcoes ORDER BY Codigo;

            INSERT armazenamento.PacotesEspaco (Codigo, Nome, EspacoBytes, ValorMensal)
            VALUES ({provedor.ToString("N")}, N'Espaço adicional', 1024, 5.00);
            INSERT armazenamento.CiclosArmazenamento (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo,
                CotaPlanoBytes, CotaAdicionalBytes, EspacoUtilizadoBytes, EspacoReservadoBytes)
            VALUES ({titular.UsuarioId}, N'atual', {inicio}, {fim}, 2048, 1024, 100, 20);
            INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, TipoOrigem, ChaveIdempotencia, StatusTransacao, Valor)
            VALUES ({pagamento}, {titular.UsuarioId}, 'ASSINATURA', {pagamento.ToString("N")}, 'PAGA', 10.00);
            """);

        var oferta = Assert.Single(await repo.PlanosAsync(default), p => p.CodigoPlano == "A");
        Assert.True(oferta.DisponivelParaVenda);
        Assert.Equal(0m, oferta.ValorMensal);
        Assert.Equal(100, oferta.FranquiaCreditos);
        var pacotes = await repo.PacotesCreditosAsync(1, default);
        Assert.Contains(pacotes, p => p.PacoteCreditoId == pacote);
        Assert.DoesNotContain(pacotes, p => p.PacoteCreditoId == inativo);
        Assert.Contains(await repo.PacotesArmazenamentoAsync(1, default), p => p.Codigo == provedor.ToString("N"));

        Assert.Equal(assinatura.AssinaturaId, (await repo.AssinaturaAsync(titular.UsuarioId, default))?.AssinaturaId);
        Assert.Null(await repo.AssinaturaAsync(outraConta.UsuarioId, default));
        var saldo = await repo.SaldoCreditosAsync(titular.UsuarioId, default);
        Assert.Equal(ciclo, saldo.CicloCreditoId);
        Assert.Equal(75, saldo.CreditosMensaisRestantes);
        Assert.Equal(15, saldo.CreditosAdicionais);
        Assert.Equal(0, (await repo.SaldoCreditosAsync(outraConta.UsuarioId, default)).CreditosAdicionais);
        Assert.Equal(operacao, Assert.Single(await repo.ConsumoAsync(titular.UsuarioId, 1, default)).OperacaoId);
        Assert.Empty(await repo.ConsumoAsync(outraConta.UsuarioId, 1, default));

        Assert.Equal(1024, (await repo.ArmazenamentoAsync(titular.UsuarioId, default))?.CotaAdicionalBytes);
        Assert.Null(await repo.ArmazenamentoAsync(outraConta.UsuarioId, default));
        Assert.Equal(pagamento, Assert.Single(await repo.PagamentosAsync(titular.UsuarioId, 1, default)).TransacaoId);
        Assert.Equal("PAGA", (await repo.PagamentoAsync(titular.UsuarioId, pagamento, default))?.StatusTransacao);
        Assert.Null(await repo.PagamentoAsync(outraConta.UsuarioId, pagamento, default));
        Assert.Empty(await repo.PagamentosAsync(outraConta.UsuarioId, 1, default));

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT ia.CiclosCreditos (CicloCreditoId, UsuarioId, IdentificadorCiclo, CodigoPlano, DataInicio,
                DataFim, CreditosConcedidos, CreditosRestantes)
            VALUES (NEWID(), {titular.UsuarioId}, NEWID(), 'A', {inicio}, {fim}, 100, 100);
            """);
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => repo.SaldoCreditosAsync(titular.UsuarioId, default));
    }

    [Fact]
    public async Task AlertasDeCotaRespeitamLimitesPreferenciasEVigencia()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var usuario = CriarUsuario();
        var agora = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var alertas = new AlertasArmazenamento(db, new RelogioFixo(agora));
        var inicio = agora.UtcDateTime.AddDays(-1);
        var fim = agora.UtcDateTime.AddDays(1);
        var vencido = inicio.AddDays(-1);

        Task<List<string>> TiposAsync() => db.Database.SqlQuery<string>($"""
            SELECT t.Codigo AS [Value] FROM notificacoes.Notificacoes n
            JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId
            WHERE n.UsuarioId = {usuario.UsuarioId}
            """).OrderBy(t => t).ToListAsync();

        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT armazenamento.CiclosArmazenamento
                    (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo, CotaPlanoBytes, CotaAdicionalBytes,
                     EspacoUtilizadoBytes, EspacoReservadoBytes)
                VALUES ({usuario.UsuarioId}, 'alertas-atual', {inicio}, {fim}, 800, 200, 699, 400),
                    ({usuario.UsuarioId}, 'alertas-vencido', {vencido}, {inicio}, 1000, 0, 1000, 0),
                    ({usuario.UsuarioId}, 'alertas-sem-cota', {inicio}, {fim}, 0, 0, 1, 0);

                INSERT notificacoes.PreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Habilitada)
                SELECT {usuario.UsuarioId}, t.TipoNotificacaoId, c.CanalNotificacaoId, 0
                FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
                WHERE t.Codigo = 'ARMAZENAMENTO_85' AND c.Codigo = 'APP';
                """);

            await alertas.ProcessarAsync(default);
            Assert.Empty(await TiposAsync());
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.CiclosArmazenamento SET EspacoUtilizadoBytes = 700
                WHERE UsuarioId = {usuario.UsuarioId} AND IdentificadorCiclo = 'alertas-atual'
                """);
            await alertas.ProcessarAsync(default);
            Assert.Equal("ARMAZENAMENTO_70", Assert.Single(await TiposAsync()));

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.CiclosArmazenamento SET EspacoUtilizadoBytes = 1000
                WHERE UsuarioId = {usuario.UsuarioId} AND IdentificadorCiclo = 'alertas-atual'
                """);
            await alertas.ProcessarAsync(default);
            await alertas.ProcessarAsync(default);
            Assert.Equal(new[] { "ARMAZENAMENTO_100", "ARMAZENAMENTO_70", "ARMAZENAMENTO_95" }, await TiposAsync());

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE notificacoes.PreferenciasUsuario SET Habilitada = 1 WHERE UsuarioId = {usuario.UsuarioId};
                UPDATE armazenamento.CiclosArmazenamento SET StatusCiclo = 'ENCERRADO'
                WHERE UsuarioId = {usuario.UsuarioId} AND IdentificadorCiclo = 'alertas-atual';

                INSERT armazenamento.CiclosArmazenamento
                    (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo, CotaPlanoBytes, EspacoUtilizadoBytes)
                VALUES ({usuario.UsuarioId}, 'alertas-novo', {inicio}, {fim}, 1000, 850);
                """);
            await alertas.ProcessarAsync(default);
            Assert.Equal(new[] { "ARMAZENAMENTO_100", "ARMAZENAMENTO_70", "ARMAZENAMENTO_70",
                "ARMAZENAMENTO_85", "ARMAZENAMENTO_95" }, await TiposAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {usuario.UsuarioId};
                DELETE notificacoes.PreferenciasUsuario WHERE UsuarioId = {usuario.UsuarioId};
                DELETE armazenamento.CiclosArmazenamento WHERE UsuarioId = {usuario.UsuarioId};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"comercial-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("ComercialTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
