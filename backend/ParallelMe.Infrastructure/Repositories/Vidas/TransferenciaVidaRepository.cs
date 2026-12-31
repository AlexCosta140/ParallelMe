using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class TransferenciaVidaRepository(ParallelMeDbContext db, CalculadorCapacidadeVida capacidade,
    IParametroSistemaService parametros) : ITransferenciaVidaRepository
{
    private static string Validade => TransferenciaValidade.Chave;
    private const int TamanhoPagina = 30;
    private SegurancaVida Seguranca => new(db);

    public async Task<IReadOnlyList<TransferenciaResumo>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct)
    {
        var acesso = Seguranca.VidasAcessiveis(usuario, vida);
        if (!await acesso.AnyAsync(ct))
            return null;

        var agora = DateTime.UtcNow;
        return await db.TransferenciasPropriedade.AsNoTracking()
            .Where(t => t.VidaId == vida && acesso.Any() &&
                (t.ProprietarioAtualUsuarioId == usuario || t.DestinatarioUsuarioId == usuario))
            .OrderByDescending(t => t.DataCriacao).ThenBy(t => t.TransferenciaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .Select(t => new TransferenciaResumo(t.TransferenciaId, t.ProprietarioAtualUsuarioId,
                t.DestinatarioUsuarioId, (byte)t.DestinoProprietarioAtual,
                (byte)(t.StatusTransferencia == StatusTransferenciaVidaEnum.Pendente && t.DataExpiracao <= agora
                    ? StatusTransferenciaVidaEnum.Expirada : t.StatusTransferencia), t.DataExpiracao))
            .ToListAsync(ct);
    }

    public async Task<(ResultadoTransferencia Resultado, Guid Id)> SolicitarAsync(
        Guid usuario, Guid vida, SolicitarTransferenciaRequest dados, CancellationToken ct)
    {
        if (dados.DestinatarioId == Guid.Empty || dados.DestinatarioId == usuario)
            return (ResultadoTransferencia.NaoEncontrada, Guid.Empty);

        var configuracao = await parametros.ObterObrigatoriosAsync([Validade], ct);
        var validade = configuracao.ObterInteiro(Validade);
        if (!TransferenciaValidade.Aceita(validade))
            throw new ParametroSistemaIndisponivelException("Validade da transferência inválida.");

        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearUsuarios(usuario, dados.DestinatarioId, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return (ResultadoTransferencia.NaoEncontrada, Guid.Empty);

        var dono = await Seguranca.Participantes(usuario, vida)
            .AnyAsync(p => p.Papel == PapelParticipanteVidaEnum.Proprietario, ct);
        var destinatario = await Seguranca.Participantes(dados.DestinatarioId, vida)
            .AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Proprietario, ct);
        if (!dono || !destinatario)
            return (ResultadoTransferencia.NaoEncontrada, Guid.Empty);

        var agora = DateTime.UtcNow;
        var pendentes = db.TransferenciasPropriedade
            .Where(t => t.VidaId == vida && t.StatusTransferencia == StatusTransferenciaVidaEnum.Pendente);
        if (await pendentes.AnyAsync(t => t.DataExpiracao > agora, ct))
            return (ResultadoTransferencia.Conflito, Guid.Empty);

        await pendentes.Where(t => t.DataExpiracao <= agora)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.StatusTransferencia, StatusTransferenciaVidaEnum.Expirada), ct);
        var pedido = new TransferenciaPropriedadeVida
        {
            TransferenciaId = Guid.NewGuid(), VidaId = vida, ProprietarioAtualUsuarioId = usuario,
            DestinatarioUsuarioId = dados.DestinatarioId, DataCriacao = agora,
            DataExpiracao = agora.AddDays(validade),
            DestinoProprietarioAtual = (DestinoProprietarioTransferenciaEnum)dados.DestinoProprietarioAtual
        };
        db.TransferenciasPropriedade.Add(pedido);
        db.ParticipantesVidaHistorico.Add(Evento(pedido, usuario, agora, TipoEventoParticipanteVidaEnum.TransferenciaSolicitada));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (ResultadoTransferencia.Sucesso, pedido.TransferenciaId);
    }

    public async Task<ResultadoTransferencia> ResponderAsync(Guid usuario, Guid vida, Guid transferencia,
        bool aceitar, CancellationToken ct)
    {
        var referencia = await db.TransferenciasPropriedade.AsNoTracking().SingleOrDefaultAsync(t =>
            t.TransferenciaId == transferencia && t.VidaId == vida && t.DestinatarioUsuarioId == usuario, ct);
        if (referencia is null)
            return ResultadoTransferencia.NaoEncontrada;

        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearUsuarios(usuario, referencia.ProprietarioAtualUsuarioId, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return ResultadoTransferencia.NaoEncontrada;

        var agora = DateTime.UtcNow;
        var pedido = await db.TransferenciasPropriedade.SingleOrDefaultAsync(t =>
            t.TransferenciaId == transferencia && t.VidaId == vida && t.DestinatarioUsuarioId == usuario &&
            t.StatusTransferencia == StatusTransferenciaVidaEnum.Pendente && t.DataExpiracao > agora, ct);
        if (pedido is null)
            return ResultadoTransferencia.NaoEncontrada;

        var ativo = db.ParticipantesVida.Where(p => p.VidaId == vida && p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo);
        var atual = await ativo.SingleOrDefaultAsync(p => p.UsuarioId == pedido.ProprietarioAtualUsuarioId &&
            p.Papel == PapelParticipanteVidaEnum.Proprietario, ct);
        var destino = await ativo.SingleOrDefaultAsync(p => p.UsuarioId == usuario && p.Papel != PapelParticipanteVidaEnum.Proprietario, ct);
        if (atual is null || destino is null)
            return ResultadoTransferencia.NaoEncontrada;

        if (aceitar)
        {
            var limite = await capacidade.CalcularAsync(usuario, ct);
            if (!limite.Disponivel)
                return ResultadoTransferencia.CapacidadeIndisponivel;
            if (!limite.PodeCriarVida)
                return ResultadoTransferencia.SemCapacidade;

            if (pedido.DestinoProprietarioAtual == DestinoProprietarioTransferenciaEnum.SairDaVida)
            {
                atual.StatusParticipacao = StatusParticipacaoVidaEnum.SaiuDaVida;
                atual.DataSaida = agora;
            }
            else
            {
                atual.Papel = pedido.DestinoProprietarioAtual == DestinoProprietarioTransferenciaEnum.PermanecerEditor
                    ? PapelParticipanteVidaEnum.Editor : PapelParticipanteVidaEnum.Leitor;
            }
            atual.DataAlteracao = agora;
            // Libera a restrição de proprietário único antes de promover o destinatário.
            await db.SaveChangesAsync(ct);

            var anterior = destino.Papel;
            destino.Papel = PapelParticipanteVidaEnum.Proprietario;
            destino.DataAlteracao = agora;
            var evento = Evento(pedido, usuario, agora, TipoEventoParticipanteVidaEnum.PropriedadeTransferida);
            evento.PapelAnterior = anterior;
            evento.PapelNovo = destino.Papel;
            evento.DadosEvento = JsonSerializer.Serialize(new
            {
                proprietarioAnterior = atual.UsuarioId,
                destinoProprietarioAnterior = (byte)pedido.DestinoProprietarioAtual
            });
            db.ParticipantesVidaHistorico.Add(evento);
        }
        else
        {
            db.ParticipantesVidaHistorico.Add(Evento(pedido, usuario, agora, TipoEventoParticipanteVidaEnum.TransferenciaRecusada));
        }

        pedido.StatusTransferencia = aceitar ? StatusTransferenciaVidaEnum.Aceita : StatusTransferenciaVidaEnum.Recusada;
        pedido.DataResposta = agora;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ResultadoTransferencia.Sucesso;
    }

    public async Task<ResultadoTransferencia> CancelarAsync(Guid usuario, Guid vida, Guid transferencia, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Seguranca.Participantes(usuario, vida).AnyAsync(p => p.Papel == PapelParticipanteVidaEnum.Proprietario, ct))
            return ResultadoTransferencia.NaoEncontrada;

        var agora = DateTime.UtcNow;
        var pedido = await db.TransferenciasPropriedade.SingleOrDefaultAsync(t =>
            t.TransferenciaId == transferencia && t.VidaId == vida && t.ProprietarioAtualUsuarioId == usuario &&
            t.StatusTransferencia == StatusTransferenciaVidaEnum.Pendente && t.DataExpiracao > agora, ct);
        if (pedido is null)
            return ResultadoTransferencia.NaoEncontrada;

        pedido.StatusTransferencia = StatusTransferenciaVidaEnum.Cancelada;
        pedido.DataCancelamento = agora;
        pedido.MotivoCancelamento = MotivoCancelamentoTransferenciaVidaEnum.CancelamentoPeloProprietario;
        db.ParticipantesVidaHistorico.Add(Evento(pedido, usuario, agora, TipoEventoParticipanteVidaEnum.TransferenciaCancelada));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ResultadoTransferencia.Sucesso;
    }

    private async Task<bool> BloquearUsuarios(Guid primeiro, Guid segundo, CancellationToken ct)
    {
        if (primeiro.CompareTo(segundo) > 0)
            (primeiro, segundo) = (segundo, primeiro);

        return await Seguranca.BloquearUsuario(primeiro, ct) && await Seguranca.BloquearUsuario(segundo, ct);
    }

    private static ParticipanteVidaHistorico Evento(TransferenciaPropriedadeVida pedido, Guid usuario, DateTime agora,
        TipoEventoParticipanteVidaEnum tipo) => new()
        {
            VidaId = pedido.VidaId, TransferenciaId = pedido.TransferenciaId,
            UsuarioAfetadoId = pedido.DestinatarioUsuarioId, UsuarioResponsavelId = usuario,
            TipoEvento = tipo, DataEvento = agora
        };
}
