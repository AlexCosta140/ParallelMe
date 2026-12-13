using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;

using RegrasConvite = ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class ConviteVidaRepository(ParallelMeDbContext db, IParametroSistemaService parametros,
    ConfirmacaoEmail protecao) : IConviteVidaRepository
{
    internal const string TipoMensagem = "CONVITE_VIDA";
    private static string Validade => RegrasConvite.ConviteValidade.Chave;
    private static string Limite => RegrasConvite.ConviteLimite.Chave;
    private static string Intervalo => RegrasConvite.ConviteIntervalo.Chave;
    private const int TamanhoPagina = 30;
    private SegurancaVida Seguranca => new(db);

    private IQueryable<ParticipanteVida> Proprietario(Guid usuario, Guid vida) =>
        Seguranca.Participantes(usuario, vida).Where(p => p.Papel == PapelParticipanteVidaEnum.Proprietario);

    public async Task<IReadOnlyList<ConviteResumo>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct)
    {
        var acesso = Seguranca.VidasAcessiveis(usuario, vida).Where(v => Proprietario(usuario, vida).Any());
        if (!await acesso.AnyAsync(ct))
            return null;

        var agora = DateTime.UtcNow;
        return await db.ConvitesVida.AsNoTracking().Where(c => c.VidaId == vida && acesso.Any())
            .OrderByDescending(c => c.DataCriacao).ThenBy(c => c.ConviteId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .Select(c => new ConviteResumo(c.ConviteId, c.EmailDestino, (byte)c.PapelConvidado,
                (byte)(c.StatusConvite == StatusConviteVidaEnum.Pendente && c.DataExpiracao <= agora
                    ? StatusConviteVidaEnum.Expirado : c.StatusConvite), c.DataExpiracao))
            .ToListAsync(ct);
    }

    public async Task<(StatusOperacaoConvite Status, Guid Id)> CriarAsync(
        Guid usuario, Guid vida, CriarConviteRequest dados, CancellationToken ct)
    {
        var config = await parametros.ObterObrigatoriosAsync([Validade, Limite, Intervalo], ct);
        var validade = config.ObterInteiro(Validade);
        var limite = config.ObterInteiro(Limite);
        var intervalo = config.ObterInteiro(Intervalo);
        if (!RegrasConvite.ConviteValidade.Aceita(validade) || !RegrasConvite.ConviteLimite.Aceita(limite) || !RegrasConvite.ConviteIntervalo.Aceita(intervalo))
            throw new ParametroSistemaIndisponivelException("Parâmetros de convite inválidos.");
        var chave = protecao.LerChave("ConfirmacaoEmail:ChaveOutbox");

        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (!await BloquearProprietario(usuario, vida, ct))
            return (StatusOperacaoConvite.NaoEncontrado, Guid.Empty);

        var email = dados.Email.Trim();
        var normalizado = email.ToUpperInvariant();
        if (await db.ParticipantesVida.AsNoTracking().AnyAsync(p => p.VidaId == vida &&
            p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo &&
            db.Usuarios.Any(u => u.UsuarioId == p.UsuarioId && u.EmailNormalizado == normalizado), ct))
            return (StatusOperacaoConvite.Conflito, Guid.Empty);

        var agora = DateTime.UtcNow;
        var recentes = agora.AddMinutes(-intervalo);
        if (await db.ConvitesVida.AsNoTracking().AnyAsync(c => c.VidaId == vida &&
            c.EmailDestinoNormalizado == normalizado && c.DataUltimoEnvio > recentes, ct))
            return (StatusOperacaoConvite.Aguarde, Guid.Empty);

        var pendentes = db.ConvitesVida.Where(c => c.VidaId == vida && c.StatusConvite == StatusConviteVidaEnum.Pendente);
        if (await pendentes.CountAsync(c => c.DataExpiracao > agora && c.EmailDestinoNormalizado != normalizado, ct) >= limite)
            return (StatusOperacaoConvite.Limite, Guid.Empty);

        await pendentes.Where(c => c.DataExpiracao <= agora)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.StatusConvite, StatusConviteVidaEnum.Expirado), ct);
        var substituido = await pendentes.Where(c => c.EmailDestinoNormalizado == normalizado).SingleOrDefaultAsync(ct);
        if (substituido is not null)
        {
            substituido.StatusConvite = StatusConviteVidaEnum.Revogado;
            substituido.DataRevogacao = agora;
            await db.SaveChangesAsync(ct);
        }

        var token = RandomNumberGenerator.GetBytes(32);
        var convite = new ConviteVida
        {
            ConviteId = Guid.NewGuid(), VidaId = vida, EmailDestino = email,
            EmailDestinoNormalizado = normalizado, PapelConvidado = (PapelParticipanteVidaEnum)dados.Papel,
            ConvidadoPorUsuarioId = usuario, TokenHash = SHA256.HashData(token), DataCriacao = agora,
            DataUltimoEnvio = agora, DataExpiracao = agora.AddDays(validade)
        };
        db.ConvitesVida.Add(convite);
        db.ParticipantesVidaHistorico.Add(Evento(convite, usuario, agora,
            substituido is null ? TipoEventoParticipanteVidaEnum.ConviteEnviado : TipoEventoParticipanteVidaEnum.ConviteReenviado));
        await db.SaveChangesAsync(ct);

        var id = convite.ConviteId;
        var destino = ConfirmacaoEmail.Cifrar(chave, id, "destino", email);
        var assunto = ConfirmacaoEmail.Cifrar(chave, id, "assunto", "Você recebeu um convite no ParallelMe");
        var corpo = ConfirmacaoEmail.Cifrar(chave, id, "corpo",
            $"Entre com o endereço convidado e use o token {Convert.ToHexString(token)}. Validade: {validade} dias.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT notificacoes.EmailOutbox (EmailOutboxId, TipoMensagem, ChaveIdempotencia,
                DestinoCifrado, AssuntoCifrado, CorpoCifrado, VersaoChaveCifragem)
            VALUES ({id}, {TipoMensagem}, {id.ToString("N")}, {destino}, {assunto}, {corpo}, {ConfirmacaoEmail.VersaoChave});
            """, ct);
        await tx.CommitAsync(ct);
        return (StatusOperacaoConvite.Sucesso, id);
    }

    public async Task<StatusOperacaoConvite> RevogarAsync(Guid usuario, Guid vida, Guid convite, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearProprietario(usuario, vida, ct))
            return StatusOperacaoConvite.NaoEncontrado;

        var agora = DateTime.UtcNow;
        var registro = await db.ConvitesVida.SingleOrDefaultAsync(c => c.ConviteId == convite && c.VidaId == vida &&
            c.StatusConvite == StatusConviteVidaEnum.Pendente && c.DataExpiracao > agora, ct);
        if (registro is null)
            return StatusOperacaoConvite.NaoEncontrado;
        registro.StatusConvite = StatusConviteVidaEnum.Revogado;
        registro.DataRevogacao = agora;
        db.ParticipantesVidaHistorico.Add(Evento(registro, usuario, agora, TipoEventoParticipanteVidaEnum.ConviteRevogado));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return StatusOperacaoConvite.Sucesso;
    }

    public async Task<StatusOperacaoConvite> ResponderAsync(Guid usuario, string token, bool aceitar, CancellationToken ct)
    {
        if (token.Length != 64 || !token.All(Uri.IsHexDigit))
            return StatusOperacaoConvite.NaoEncontrado;

        var hash = SHA256.HashData(Convert.FromHexString(token));
        var original = await db.ConvitesVida.AsNoTracking().SingleOrDefaultAsync(c => c.TokenHash == hash, ct);
        if (original is null)
            return StatusOperacaoConvite.NaoEncontrado;

        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(original.VidaId, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return StatusOperacaoConvite.NaoEncontrado;

        var agora = DateTime.UtcNow;
        var registro = await db.ConvitesVida.SingleOrDefaultAsync(c => c.ConviteId == original.ConviteId &&
            c.StatusConvite == StatusConviteVidaEnum.Pendente && c.DataExpiracao > agora &&
            (c.UsuarioConvidadoId == null || c.UsuarioConvidadoId == usuario) &&
            Seguranca.Elegiveis(usuario).Any(u => u.EmailNormalizado == c.EmailDestinoNormalizado), ct);
        if (registro is null)
            return StatusOperacaoConvite.NaoEncontrado;

        var anterior = aceitar ? await db.ParticipantesVida.SingleOrDefaultAsync(p => p.VidaId == registro.VidaId &&
            p.UsuarioId == usuario, ct) : null;
        if (anterior?.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo)
            return StatusOperacaoConvite.Conflito;

        if (aceitar)
        {
            var participante = anterior ?? new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), VidaId = registro.VidaId, UsuarioId = usuario
            };
            participante.Papel = registro.PapelConvidado;
            participante.StatusParticipacao = StatusParticipacaoVidaEnum.Ativo;
            participante.DataEntrada = agora;
            participante.DataSaida = null;
            participante.DataAlteracao = agora;
            participante.AdicionadoPorUsuarioId = registro.ConvidadoPorUsuarioId;
            if (anterior is null)
                db.ParticipantesVida.Add(participante);
        }

        registro.StatusConvite = aceitar ? StatusConviteVidaEnum.Aceito : StatusConviteVidaEnum.Recusado;
        registro.UsuarioConvidadoId = usuario;
        registro.DataResposta = agora;
        db.ParticipantesVidaHistorico.Add(Evento(registro, usuario, agora, aceitar
            ? anterior is null ? TipoEventoParticipanteVidaEnum.ConviteAceito : TipoEventoParticipanteVidaEnum.ParticipacaoReativada
            : TipoEventoParticipanteVidaEnum.ConviteRecusado));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return StatusOperacaoConvite.Sucesso;
    }

    private async Task<bool> BloquearProprietario(Guid usuario, Guid vida, CancellationToken ct) =>
        await Seguranca.BloquearUsuario(usuario, ct) &&
        (await Seguranca.BloquearVida(vida, ct))?.StatusVida == StatusVidaEnum.Ativa &&
        await Proprietario(usuario, vida).AnyAsync(ct);

    private static ParticipanteVidaHistorico Evento(ConviteVida convite, Guid usuario, DateTime data,
        TipoEventoParticipanteVidaEnum tipo) => new()
        {
            VidaId = convite.VidaId, ConviteId = convite.ConviteId, UsuarioResponsavelId = usuario,
            UsuarioAfetadoId = convite.UsuarioConvidadoId, EmailAfetado = convite.EmailDestino,
            PapelNovo = convite.PapelConvidado, TipoEvento = tipo, DataEvento = data
        };
}
