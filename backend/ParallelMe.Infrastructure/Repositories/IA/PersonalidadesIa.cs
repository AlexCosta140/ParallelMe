using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed class PersonalidadesIa(ParallelMeDbContext db) : IPersonalidadesIa
{
    private SegurancaVida Seguranca => new(db);

    public async Task<IReadOnlyList<PersonalidadeIaOpcao>?> CatalogoAsync(Guid usuario, CancellationToken ct)
    {
        if (!await Seguranca.Elegiveis(usuario).AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<PersonalidadeIaOpcao>($"""
            SELECT PersonalidadeId, Codigo, Nome, Descricao FROM ia.Personalidades
            WHERE Ativa = 1 AND DisponivelUsuario = 1
            ORDER BY OrdemExibicao, Nome, PersonalidadeId
            """).ToListAsync(ct);
    }

    public async Task<(bool Acessivel, PersonalidadeIaEfetiva? Efetiva)> ConsultarAsync(
        Guid usuario, Guid? vida, Guid? conversa, CancellationToken ct)
    {
        if (!await PodeConfigurarAsync(usuario, vida, conversa, ct))
            return (false, null);

        var efetiva = await db.Database.SqlQuery<PersonalidadeIaEfetiva>($"""
            SELECT PersonalidadeId, Codigo, Nome, Escopo, EstiloPersonalizado
            FROM ia.PersonalidadeEfetiva({usuario}, {vida}, {conversa})
            """).SingleOrDefaultAsync(ct);
        return (true, efetiva);
    }

    public async Task<ResultadoPersonalidadeIa> ConfigurarAsync(Guid usuario, Guid? vida, Guid? conversa,
        PersonalidadeIaRequest? dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (vida is Guid vidaId && (await Seguranca.BloquearVida(vidaId, ct))?.StatusVida != StatusVidaEnum.Ativa) ||
            !await PodeConfigurarAsync(usuario, vida, conversa, ct))
            return ResultadoPersonalidadeIa.NaoEncontrada;

        var estilo = dados?.EstiloPersonalizado?.Trim();
        if (dados is not null)
        {
            var codigo = await db.Database.SqlQuery<string>($"""
                SELECT Codigo AS [Value] FROM ia.Personalidades
                WHERE PersonalidadeId = {dados.PersonalidadeId} AND Ativa = 1 AND DisponivelUsuario = 1
                """).SingleOrDefaultAsync(ct);
            if (estilo is { Length: > 1000 } || codigo is null || (codigo == "PERSONALIZADA" ? string.IsNullOrEmpty(estilo) : !string.IsNullOrEmpty(estilo)))
                return ResultadoPersonalidadeIa.ConfiguracaoInvalida;
        }

        estilo = string.IsNullOrEmpty(estilo) ? null : estilo;
        var personalidade = dados?.PersonalidadeId;
        if (vida is null)
            await GravarPreferenciaAsync(usuario, personalidade, estilo, ct);
        else
            await GravarEscopoAsync(usuario, conversa is null ? vida : null, conversa, personalidade, estilo, ct);
        await tx.CommitAsync(ct);
        return ResultadoPersonalidadeIa.Sucesso;
    }

    private async Task<bool> PodeConfigurarAsync(Guid usuario, Guid? vida, Guid? conversa, CancellationToken ct)
    {
        if (vida is not Guid id)
            return conversa is null && await Seguranca.Elegiveis(usuario).AnyAsync(ct);
        if (!await Seguranca.VidasAcessiveis(usuario, id).AnyAsync(ct))
            return false;
        if (conversa is null)
            return await Seguranca.Participantes(usuario, id).AnyAsync(p => p.Papel == PapelParticipanteVidaEnum.Proprietario, ct);

        return await Seguranca.Participantes(usuario, id).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct)
            && await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM ia.Conversas
                WHERE ConversaId = {conversa} AND VidaId = {id} AND IniciadaPorUsuarioId = {usuario}
                    AND StatusConversa IN (1,2)
                """).AnyAsync(ct);
    }

    private Task GravarPreferenciaAsync(Guid usuario, Guid? personalidade, string? estilo, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.ConfiguracoesPersonalidade
            SET PersonalidadeId = COALESCE({personalidade}, PersonalidadeId), EstiloPersonalizado = {estilo},
                Ativa = CASE WHEN {personalidade} IS NULL THEN 0 ELSE 1 END,
                AlteradaPorUsuarioId = {usuario}, DataAlteracao = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario} AND Escopo = 2 AND Ativa = 1;

            IF @@ROWCOUNT = 0 AND {personalidade} IS NOT NULL
                INSERT ia.ConfiguracoesPersonalidade (Escopo, UsuarioId, PersonalidadeId, EstiloPersonalizado, AlteradaPorUsuarioId)
                VALUES (2, {usuario}, {personalidade}, {estilo}, {usuario});
            """, ct);

    private Task GravarEscopoAsync(Guid usuario, Guid? vida, Guid? conversa, Guid? personalidade, string? estilo,
        CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @id uniqueidentifier, @anterior uniqueidentifier, @estiloAnterior nvarchar(1000);
            SELECT @id = ConfiguracaoEscopoId, @anterior = PersonalidadeId, @estiloAnterior = EstiloPersonalizado
            FROM ia.ConfiguracoesPersonalidadeEscopo
            WHERE Ativa = 1 AND (VidaId = {vida} OR ConversaId = {conversa});

            IF @id IS NULL AND {personalidade} IS NULL RETURN;
            IF @anterior = {personalidade} AND (
                (@estiloAnterior IS NULL AND {estilo} IS NULL) OR
                CONVERT(varbinary(max), @estiloAnterior) = CONVERT(varbinary(max), {estilo})) RETURN;

            IF @id IS NULL
                INSERT ia.ConfiguracoesPersonalidadeEscopo
                    (VidaId, ConversaId, PersonalidadeId, EstiloPersonalizado, AlteradaPorUsuarioId)
                VALUES ({vida}, {conversa}, {personalidade}, {estilo}, {usuario});
            ELSE
                UPDATE ia.ConfiguracoesPersonalidadeEscopo
                SET PersonalidadeId = COALESCE({personalidade}, PersonalidadeId), EstiloPersonalizado = {estilo},
                    Ativa = CASE WHEN {personalidade} IS NULL THEN 0 ELSE 1 END,
                    AlteradaPorUsuarioId = {usuario}, DataAlteracao = SYSUTCDATETIME()
                WHERE ConfiguracaoEscopoId = @id;

            INSERT ia.HistoricoPersonalidadeEscopo
                (VidaId, ConversaId, PersonalidadeAnteriorId, PersonalidadeNovaId, AlteradaPorUsuarioId, Acao)
            VALUES ({vida}, {conversa}, @anterior, {personalidade}, {usuario},
                CASE WHEN @anterior IS NULL THEN 'DEFINIDA' WHEN {personalidade} IS NULL THEN 'REMOVIDA' ELSE 'ALTERADA' END);
            """, ct);
}
