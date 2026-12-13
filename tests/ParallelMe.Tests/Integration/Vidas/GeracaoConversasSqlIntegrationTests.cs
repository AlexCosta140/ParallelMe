using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Infrastructure.Repositories.Comercial;
using ParallelMe.Infrastructure.Repositories.IA;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Application.DTOs.Vidas;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

[Collection("Comercial SQL exclusivo")]
public sealed partial class GeracaoConversasSqlIntegrationTests
{
    [Fact]
    public async Task RespostaUsaContextoPermitidoELiquidaReservaUmaVez()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var convidado = CriarUsuario();
        var vida = Guid.NewGuid();
        var conversa = Guid.Empty;
        var repo = new ConversasVida(db);
        var provedor = await db.Database.SqlQuery<Guid>($"""
            SELECT ProvedorId AS [Value] FROM ia.Provedores WHERE Codigo = 'OPENAI'
            """).SingleOrDefaultAsync();
        var criouProvedor = provedor == Guid.Empty;
        if (criouProvedor)
            provedor = Guid.NewGuid();
        var modelo = Guid.NewGuid();
        var configPlano = Guid.NewGuid();
        var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "B");
        var funcao = await db.Database.SqlQuery<Guid>($"""
            SELECT FuncaoId AS [Value] FROM ia.Funcoes WHERE Codigo = 'CONVERSA'
            """).SingleAsync();
        var configuracoesPadrao = await db.Database.SqlQuery<string>($"""
            SELECT CONCAT(c.CodigoPlano, ':', m.CodigoModelo) AS [Value]
            FROM ia.ConfiguracoesPlano c JOIN ia.Modelos m ON m.ModeloId = c.ModeloId
            WHERE c.FuncaoId = {funcao} AND c.Ativa = 1
            """).OrderBy(c => c).ToListAsync();
        Assert.Equal(new[] { "A:gpt-4.1-nano", "B:gpt-4.1-mini", "C:gpt-4.1-mini" }, configuracoesPadrao);
        var configAnterior = await db.Database.SqlQuery<Guid>($"""
            SELECT ConfiguracaoPlanoId AS [Value] FROM ia.ConfiguracoesPlano
            WHERE CodigoPlano = 'B' AND FuncaoId = {funcao} AND Ativa = 1
            """).SingleOrDefaultAsync();
        try
        {
            db.AddRange(autor, convidado, new Vida
            {
                VidaId = vida, Nome = "Vida das memórias usadas", StatusVida = StatusVidaEnum.Ativa, DataCriacao = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.Add(new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = autor.UsuarioId,
                Papel = PapelParticipanteVidaEnum.Proprietario, DataEntrada = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            db.Add(new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = convidado.UsuarioId,
                Papel = PapelParticipanteVidaEnum.Leitor, DataEntrada = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var criada = await repo.CriarAsync(autor.UsuarioId, vida, null, default);
            Assert.Equal(OperacaoConversa.Sucesso, criada.Resultado);
            conversa = criada.Id;
            var agora = DateTime.UtcNow;
            var inicio = agora.AddDays(-1);
            var fim = agora.AddDays(20);
            var publica = Guid.NewGuid();
            var privada = Guid.NewGuid();
            var bloqueada = Guid.NewGuid();
            db.Assinaturas.Add(new Assinatura
            {
                AssinaturaId = Guid.NewGuid(), UsuarioId = autor.UsuarioId, PlanoId = plano.PlanoId,
                StatusAssinatura = "ATIVA", DataContratacao = inicio, DataInicioVigencia = inicio, DataFimPeriodoAtual = fim
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            if (criouProvedor)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT ia.Provedores (ProvedorId, Codigo, Nome) VALUES ({provedor}, N'OPENAI', N'OpenAI teste');
                    """);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.ConfiguracoesPlano SET Ativa = 0 WHERE ConfiguracaoPlanoId = {configAnterior};
                INSERT ia.Modelos (ModeloId, ProvedorId, CodigoModelo, NomeExibicao)
                VALUES ({modelo}, {provedor}, {modelo.ToString("N")}, N'Modelo teste');
                INSERT ia.ConfiguracoesPlano (ConfiguracaoPlanoId, CodigoPlano, FuncaoId, ModeloId, ParametrosJson)
                VALUES ({configPlano}, 'B', {funcao}, {modelo}, {JsonSerializer.Serialize(new { creditosPorResposta = 5, maxTokensSaida = 256 })});
                INSERT ia.CiclosCreditos (UsuarioId, IdentificadorCiclo, CodigoPlano, DataInicio, DataFim,
                    CreditosConcedidos, CreditosRestantes) VALUES ({autor.UsuarioId}, NEWID(), 'B', {inicio}, {fim}, 3, 3);
                INSERT ia.SaldosCreditosAdicionais (UsuarioId, CreditosDisponiveis) VALUES ({autor.UsuarioId}, 9);
                INSERT memorias.Memorias (MemoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade)
                VALUES ({publica}, {vida}, {autor.UsuarioId}, N'Memória pública', N'PUBLICA_PERMITIDA', 1),
                    ({privada}, {vida}, {autor.UsuarioId}, N'Memória privada', N'PRIVADA_OMITIDA', 2),
                    ({bloqueada}, {vida}, {autor.UsuarioId}, N'Memória bloqueada', N'BLOQUEADA_OMITIDA', 1);
                """);
            await repo.AlterarBloqueioMemoriaAsync(autor.UsuarioId, vida, conversa, bloqueada, true, default);
            var compartilhamento = await repo.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = 1, Destinatarios = [convidado.UsuarioId] }, default);
            Assert.Equal(OperacaoConversa.Sucesso, compartilhamento.Resultado);

            var personalidades = new PersonalidadesIa(db);
            var catalogoPersonalidades = (await personalidades.CatalogoAsync(autor.UsuarioId, default))!;
            var amigavel = Assert.Single(catalogoPersonalidades, p => p.Codigo == "AMIGAVEL");
            var profissional = Assert.Single(catalogoPersonalidades, p => p.Codigo == "PROFISSIONAL");
            var personalizada = Assert.Single(catalogoPersonalidades, p => p.Codigo == "PERSONALIZADA");

            Assert.Equal(1, (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.Escopo);
            Assert.Equal(ResultadoPersonalidadeIa.Sucesso,
                await personalidades.ConfigurarAsync(autor.UsuarioId, null, null, new(amigavel.PersonalidadeId, null), default));
            Assert.Equal(amigavel.PersonalidadeId,
                (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.PersonalidadeId);
            Assert.Equal(ResultadoPersonalidadeIa.NaoEncontrada,
                await personalidades.ConfigurarAsync(convidado.UsuarioId, vida, null, new(profissional.PersonalidadeId, null), default));
            Assert.Equal(ResultadoPersonalidadeIa.Sucesso,
                await personalidades.ConfigurarAsync(autor.UsuarioId, vida, null, new(profissional.PersonalidadeId, null), default));
            Assert.Equal(profissional.PersonalidadeId,
                (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.PersonalidadeId);
            Assert.False((await personalidades.ConsultarAsync(convidado.UsuarioId, vida, conversa, default)).Acessivel);
            Assert.Equal(ResultadoPersonalidadeIa.ConfiguracaoInvalida,
                await personalidades.ConfigurarAsync(autor.UsuarioId, vida, conversa, new(personalizada.PersonalidadeId, null), default));
            Assert.Equal(ResultadoPersonalidadeIa.Sucesso,
                await personalidades.ConfigurarAsync(autor.UsuarioId, vida, conversa,
                    new(personalizada.PersonalidadeId, "Prefiro frases curtas."), default));
            Assert.Equal("Prefiro frases curtas.",
                (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.EstiloPersonalizado);

            var config = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["OpenAI:ApiKey"] = "teste-sem-credencial-real" }).Build();
            var remoto = new OpenAiSimulada();
            using var http = new HttpClient(remoto);
            var geracao = new GeracaoConversas(db, [new OpenAiConversas(http, config)]);
            var dados = new EnviarMensagemConversaRequest { OperacaoId = Guid.NewGuid(), Mensagem = "Toco piano há dez anos. E se eu estudar música?" };
            Assert.Equal(ResultadoGeracaoConversa.Proibida,
                (await geracao.EnviarAsync(convidado.UsuarioId, vida, conversa, dados, default)).Resultado);

            var semCredencial = new GeracaoConversas(db,
                [new OpenAiConversas(http, new ConfigurationBuilder().Build())]);
            Assert.Equal(ResultadoGeracaoConversa.Indisponivel,
                (await semCredencial.EnviarAsync(autor.UsuarioId, vida, conversa, dados, default)).Resultado);
            Assert.Equal(0, remoto.Chamadas);

            var resposta = await geracao.EnviarAsync(autor.UsuarioId, vida, conversa, dados, default);
            Assert.Equal(ResultadoGeracaoConversa.Sucesso, resposta.Resultado);
            Assert.Equal("Isso é uma hipótese.", resposta.Resposta?.Conteudo);
            var conversaOriginal = Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default))!,
                c => c.CompartilhamentoId is null);
            Assert.Equal("Estudos de música", conversaOriginal.TituloSugerido);
            Assert.True(string.IsNullOrWhiteSpace(conversaOriginal.Titulo));
            var conversaCompartilhada = Assert.Single((await repo.ListarAsync(convidado.UsuarioId, vida, 1, default))!);
            Assert.Null(conversaCompartilhada.TituloSugerido);
            Assert.True(string.IsNullOrWhiteSpace(conversaCompartilhada.Titulo));

            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.EditarAsync(autor.UsuarioId, vida, conversa, "Meus estudos de piano", null, default));
            var editada = Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default))!,
                c => c.CompartilhamentoId is null);
            Assert.Equal("Meus estudos de piano", editada.Titulo);
            Assert.Null(editada.TituloSugerido);
            var repetida = await geracao.EnviarAsync(autor.UsuarioId, vida, conversa, dados, default);
            Assert.Equal(resposta.Resposta, repetida.Resposta);
            Assert.Equal(1, remoto.Chamadas);
            var catalogo = new ConsultasComerciais(db);
            var saldo = await catalogo.SaldoCreditosAsync(autor.UsuarioId, default);
            Assert.Equal(0, saldo.CreditosMensaisRestantes);
            Assert.Equal(7, saldo.CreditosAdicionais);
            var usadas = await repo.MemoriasUtilizadasAsync(convidado.UsuarioId, vida, conversa,
                resposta.Resposta!.MensagemId, compartilhamento.Id, 1, default);
            Assert.Equal(publica, Assert.Single(usadas!).MemoriaId);

            remoto.Falhar = true;
            var falhou = await geracao.EnviarAsync(autor.UsuarioId, vida, conversa,
                new() { OperacaoId = Guid.NewGuid(), Mensagem = "Outra hipótese" }, default);
            Assert.Equal(ResultadoGeracaoConversa.Falhou, falhou.Resultado);
            Assert.Equal(7, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);
            Assert.Equal(2, (await repo.MensagensAsync(autor.UsuarioId, vida, conversa, null, 1, default))!.Count);

            var abandonada = Guid.NewGuid();
            var ciclo = saldo.CicloCreditoId!.Value;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC ia.usp_ReservarCreditos @OperacaoId={abandonada}, @UsuarioId={autor.UsuarioId},
                    @CicloCreditoId={ciclo}, @FuncaoId={funcao}, @ModeloId={modelo}, @VersaoConfiguracao=1, @CreditosReservados=5;
                INSERT ia.Mensagens (ConversaId, CodigoOperacao, NumeroSequencial, Papel, Conteudo,
                    StatusMensagem, DataInicioProcessamento)
                VALUES ({conversa}, {abandonada}, 5, 3, N'', 2, {agora.AddMinutes(-3)});
                """);
            var pendente = Assert.Single(await geracao.ListarVencidasAsync(default), p => p.OperacaoId == abandonada);
            await geracao.EncerrarVencidaAsync(pendente, default);
            await geracao.EncerrarVencidaAsync(pendente, default);
            Assert.Equal(7, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);

            remoto.Falhar = false;
            remoto.AguardarInterrupcao = true;
            var dadosInterrompidos = new EnviarMensagemConversaRequest
            {
                OperacaoId = Guid.NewGuid(),
                Mensagem = "Hipótese interrompida"
            };
            await using var dbInterrupcao = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
                .UseSqlServer(conexao).Options);
            var interrupcao = new GeracaoConversas(dbInterrupcao, [new OpenAiConversas(http, config)]);
            using var limiteTeste = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var emAndamento = geracao.EnviarAsync(autor.UsuarioId, vida, conversa, dadosInterrompidos, limiteTeste.Token);
            await remoto.InicioInterrupcao.Task.WaitAsync(limiteTeste.Token);
            Assert.Equal(ResultadoGeracaoConversa.NaoEncontrada,
                await interrupcao.InterromperAsync(convidado.UsuarioId, vida, conversa, dadosInterrompidos.OperacaoId, limiteTeste.Token));
            Assert.Equal(ResultadoGeracaoConversa.Conflito,
                await interrupcao.InterromperAsync(autor.UsuarioId, vida, conversa, dados.OperacaoId, limiteTeste.Token));
            Assert.Equal(ResultadoGeracaoConversa.Interrompida,
                await interrupcao.InterromperAsync(autor.UsuarioId, vida, conversa, dadosInterrompidos.OperacaoId, limiteTeste.Token));
            Assert.Equal(ResultadoGeracaoConversa.Interrompida,
                await interrupcao.InterromperAsync(autor.UsuarioId, vida, conversa, dadosInterrompidos.OperacaoId, limiteTeste.Token));
            await remoto.CancelamentoObservado.Task.WaitAsync(limiteTeste.Token);
            Assert.Equal(ResultadoGeracaoConversa.Interrompida, (await emAndamento).Resultado);
            Assert.Equal(ResultadoGeracaoConversa.Interrompida,
                (await geracao.EnviarAsync(autor.UsuarioId, vida, conversa, dadosInterrompidos, default)).Resultado);
            Assert.Equal("CANCELADO", await db.Database.SqlQuery<string>($"""
                SELECT StatusConsumo AS [Value] FROM ia.Consumo WHERE OperacaoId = {dadosInterrompidos.OperacaoId}
                """).SingleAsync());
            Assert.Equal(7, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);
            Assert.Equal(2, (await repo.MensagensAsync(autor.UsuarioId, vida, conversa, null, 1, default))!.Count);

            remoto.AguardarInterrupcao = false;
            remoto.VerificarRegeneracao = true;
            var operacaoRegenerada = Guid.NewGuid();
            var original = resposta.Resposta!.MensagemId;
            Assert.Equal(ResultadoGeracaoConversa.Proibida,
                (await geracao.RegenerarAsync(convidado.UsuarioId, vida, conversa, original, operacaoRegenerada, default)).Resultado);

            var regenerada = await geracao.RegenerarAsync(autor.UsuarioId, vida, conversa, original, operacaoRegenerada, default);
            Assert.Equal(ResultadoGeracaoConversa.Sucesso, regenerada.Resultado);
            Assert.Equal(original, regenerada.Resposta?.RespostaOriginalId);
            Assert.Equal("Uma nova hipótese.", regenerada.Resposta?.Conteudo);
            Assert.Equal(regenerada,
                await geracao.RegenerarAsync(autor.UsuarioId, vida, conversa, original, operacaoRegenerada, default));
            Assert.Equal(ResultadoGeracaoConversa.Conflito,
                (await geracao.EnviarAsync(autor.UsuarioId, vida, conversa,
                    new() { OperacaoId = operacaoRegenerada, Mensagem = dados.Mensagem }, default)).Resultado);

            var historico = await repo.MensagensAsync(autor.UsuarioId, vida, conversa, null, 1, default);
            Assert.Collection(historico!,
                pedido => Assert.Equal(dados.Mensagem, pedido.Conteudo),
                primeira => Assert.Equal(original, primeira.MensagemId),
                versao => Assert.Equal(original, versao.RespostaOriginalId));
            var resumo = await repo.ResumirAsync(autor.UsuarioId, vida, conversa, null, default);
            Assert.Equal(3, resumo!.MensagensAnalisadas);
            Assert.Equal(new[] { dados.Mensagem, "Uma nova hipótese." }, resumo.Trechos.Select(t => t.Conteudo));
            Assert.Equal(2, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);

            var copia = await repo.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = 2, Destinatarios = [convidado.UsuarioId] }, default);
            Assert.Equal(OperacaoConversa.Sucesso, copia.Resultado);
            var mensagensCopia = await repo.MensagensAsync(convidado.UsuarioId, vida, conversa, copia.Id, 1, default);
            Assert.Equal(original, Assert.Single(mensagensCopia!,
                m => m.MensagemId == regenerada.Resposta!.MensagemId).RespostaOriginalId);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = 0 WHERE UsuarioId = {autor.UsuarioId};
                """);
            Assert.Equal(ResultadoGeracaoConversa.SaldoInsuficiente,
                (await geracao.EnviarAsync(autor.UsuarioId, vida, conversa,
                    new() { OperacaoId = Guid.NewGuid(), Mensagem = "Nova tentativa" }, default)).Resultado);
            Assert.Equal(4, remoto.Chamadas);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Assinaturas
                SET PlanoId = (SELECT PlanoId FROM assinaturas.Planos WHERE CodigoPlano = 'C')
                WHERE UsuarioId = {autor.UsuarioId};
                UPDATE ia.CiclosCreditos SET CodigoPlano = 'C' WHERE CicloCreditoId = {ciclo};
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = 3 WHERE UsuarioId = {autor.UsuarioId};
                """);
            remoto.VerificarRegeneracao = false;
            remoto.ModeloEsperado = "gpt-4.1";
            var operacaoComplexa = Guid.NewGuid();
            Assert.Equal(ResultadoGeracaoConversa.Sucesso, (await geracao.EnviarAsync(autor.UsuarioId, vida, conversa,
                new() { OperacaoId = operacaoComplexa, Mensagem = new string('a', 3100) }, default)).Resultado);
            Assert.Equal("gpt-4.1", await db.Database.SqlQuery<string>($"""
                SELECT m.CodigoModelo AS [Value] FROM ia.Consumo c JOIN ia.Modelos m ON m.ModeloId = c.ModeloId
                WHERE c.OperacaoId = {operacaoComplexa}
                """).SingleAsync());
            Assert.Equal(0, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = 6 WHERE UsuarioId = {autor.UsuarioId};
                """);
            await ValidarSimulacaoHttpAsync(conexao, autor.UsuarioId, vida, conversa);
            Assert.Equal(3, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);


            Assert.Equal(ResultadoPersonalidadeIa.Sucesso,
                await personalidades.ConfigurarAsync(autor.UsuarioId, vida, conversa, null, default));
            Assert.Equal(3, (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.Escopo);
            Assert.Equal(ResultadoPersonalidadeIa.Sucesso,
                await personalidades.ConfigurarAsync(autor.UsuarioId, vida, null, null, default));
            Assert.Equal(2, (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.Escopo);
            Assert.Equal(ResultadoPersonalidadeIa.Sucesso,
                await personalidades.ConfigurarAsync(autor.UsuarioId, null, null, null, default));
            Assert.Equal(1, (await personalidades.ConsultarAsync(autor.UsuarioId, vida, conversa, default)).Efetiva!.Escopo);

            var aposRegeneracao = Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default))!,
                c => c.CompartilhamentoId is null);
            Assert.Equal("Meus estudos de piano", aposRegeneracao.Titulo);
            Assert.Null(aposRegeneracao.TituloSugerido);

            var memorias = new MemoriaRepository(db);
            var sugestao = Assert.Single((await memorias.ListarSugestoesAsync(autor.UsuarioId, vida, 1, default))!);
            Assert.Equal("Toco piano há dez anos.", sugestao.ConteudoSugerido);
            Assert.Empty((await memorias.ListarSugestoesAsync(convidado.UsuarioId, vida, 1, default))!);
            Assert.False(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM memorias.Memorias WHERE VidaId = {vida} AND Conteudo = {sugestao.ConteudoSugerido}
                """).AnyAsync());
            Assert.Equal(1, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM memorias.SugestaoMemoriaFontes f
                JOIN ia.Mensagens m ON m.MensagemId = f.MensagemId AND m.Papel = 2
                WHERE f.SugestaoMemoriaId = {sugestao.SugestaoMemoriaId} AND f.ConversaId = {conversa}
                    AND m.CodigoOperacao = {dados.OperacaoId}
                """).SingleAsync());
            var decisao = new DecisaoSugestaoMemoriaRequest { Aprovar = true, Classificacao = 1 };
            Assert.Equal(ResultadoGravacaoMemoria.NaoEncontrada, (await memorias.DecidirSugestaoAsync(
                convidado.UsuarioId, vida, sugestao.SugestaoMemoriaId, decisao, default)).Resultado);
            var aprovada = await memorias.DecidirSugestaoAsync(autor.UsuarioId, vida, sugestao.SugestaoMemoriaId, decisao, default);
            Assert.Equal(ResultadoGravacaoMemoria.Sucesso, aprovada.Resultado);
            Assert.Equal(1, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM memorias.Memorias WHERE MemoriaId = {aprovada.Id}
                    AND CriadoPorUsuarioId = {autor.UsuarioId} AND Visibilidade = 2 AND Origem = 2
                """).SingleAsync());

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = 6 WHERE UsuarioId = {autor.UsuarioId};
                """);
            await ValidarSugestaoVidaHttpAsync(conexao, autor.UsuarioId, convidado.UsuarioId);
            Assert.Equal(3, (await catalogo.SaldoCreditosAsync(autor.UsuarioId, default)).CreditosAdicionais);
            Assert.Single(await db.Vidas.AsNoTracking().Where(v => v.VidaId == vida).ToListAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM ia.ConversaCompartilhamentoMensagens WHERE CompartilhamentoId IN
                    (SELECT CompartilhamentoId FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa});
                DELETE FROM ia.ConversaCompartilhamentoDestinatarios WHERE CompartilhamentoId IN
                    (SELECT CompartilhamentoId FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa});
                DELETE FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa};
                DELETE FROM ia.MemoriasExcluidasConversa WHERE ConversaId = {conversa};
                DELETE FROM ia.MemoriasUtilizadasMensagem WHERE MensagemId IN
                    (SELECT MensagemId FROM ia.Mensagens WHERE ConversaId = {conversa});
                DELETE FROM memorias.SugestaoMemoriaFontes WHERE ConversaId = {conversa};
                DELETE FROM memorias.SugestoesMemoria WHERE VidaId = {vida};
                DELETE FROM ia.Mensagens WHERE ConversaId = {conversa};
                DELETE FROM memorias.Memorias WHERE VidaId = {vida};
                DELETE FROM ia.HistoricoPersonalidadeEscopo WHERE ConversaId = {conversa} OR VidaId = {vida};
                DELETE FROM ia.ConfiguracoesPersonalidadeEscopo WHERE ConversaId = {conversa} OR VidaId = {vida};
                DELETE FROM ia.ConfiguracoesPersonalidade WHERE UsuarioId = {autor.UsuarioId};
                DELETE FROM ia.Conversas WHERE ConversaId = {conversa};

                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE ia.SugestoesVida WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.MovimentacoesCreditos WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.Consumo WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.CiclosCreditos WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.SaldosCreditosAdicionais WHERE UsuarioId = {autor.UsuarioId};
                DELETE assinaturas.Assinaturas WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.ConfiguracoesPlano WHERE ConfiguracaoPlanoId = {configPlano};
                UPDATE ia.ConfiguracoesPlano SET Ativa = 1 WHERE ConfiguracaoPlanoId = {configAnterior};
                DELETE ia.Modelos WHERE ModeloId = {modelo};
                IF {criouProvedor} = 1 DELETE ia.Provedores WHERE ProvedorId = {provedor};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private sealed class OpenAiSimulada : HttpMessageHandler
    {
        public int Chamadas { get; private set; }
        public string? ModeloEsperado { get; set; }
        public bool Falhar { get; set; }
        public bool AguardarInterrupcao { get; set; }
        public bool VerificarRegeneracao { get; set; }
        public TaskCompletionSource InicioInterrupcao { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CancelamentoObservado { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chamadas++;
            Assert.Equal("https://api.openai.com/v1/chat/completions", request.RequestUri?.AbsoluteUri);
            var texto = await request.Content!.ReadAsStringAsync(ct);
            using var json = JsonDocument.Parse(texto);
            if (ModeloEsperado is not null)
                Assert.Equal(ModeloEsperado, json.RootElement.GetProperty("model").GetString());
            Assert.False(json.RootElement.GetProperty("store").GetBoolean());
            Assert.Equal("json_object", json.RootElement.GetProperty("response_format").GetProperty("type").GetString());
            var instrucoes = json.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
            Assert.Equal(Chamadas == 1, instrucoes!.Contains("tituloSugerido", StringComparison.Ordinal));
            Assert.Contains("Prefiro frases curtas.", texto);
            Assert.Contains("PUBLICA_PERMITIDA", texto);
            Assert.DoesNotContain("PRIVADA_OMITIDA", texto);
            Assert.DoesNotContain("BLOQUEADA_OMITIDA", texto);
            if (AguardarInterrupcao)
            {
                InicioInterrupcao.TrySetResult();
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    CancelamentoObservado.TrySetResult();
                    throw;
                }
            }
            if (VerificarRegeneracao)
            {
                var mensagens = json.RootElement.GetProperty("messages").EnumerateArray().ToArray();
                var pedido = mensagens[^1];
                Assert.Equal("user", pedido.GetProperty("role").GetString());
                Assert.Equal("Toco piano há dez anos. E se eu estudar música?", pedido.GetProperty("content").GetString());
                Assert.DoesNotContain(mensagens, m => m.GetProperty("role").GetString() == "assistant");
            }
            if (Falhar)
                return new(HttpStatusCode.ServiceUnavailable);
            var conteudo = JsonSerializer.Serialize(new
            {
                resposta = VerificarRegeneracao ? "Uma nova hipótese." : "Isso é uma hipótese.",
                sugestaoMemoria = VerificarRegeneracao ? "PUBLICA_PERMITIDA" : "Toco piano há dez anos.",
                tituloSugerido = "Estudos de música"
            });
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    choices = new[] { new { message = new { content = conteudo } } },
                    usage = new { prompt_tokens = 90, completion_tokens = 7 }
                })
            };
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"contextomemorias-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("ContextoMemoriasTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }
}
