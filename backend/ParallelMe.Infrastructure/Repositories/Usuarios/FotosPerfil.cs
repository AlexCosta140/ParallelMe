using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Armazenamento;
using static ParallelMe.Application.Abstractions.Usuarios.StatusFotoPerfil;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public sealed class FotosPerfil(ParallelMeDbContext db, IObjetosPrivados? objetos = null) : IFotoPerfil
{
    private sealed record FotoHibrida(string TipoMime, byte[]? Conteudo, Guid? ChaveNuvem, byte[]? HashNuvem);

    public async Task<FotoPerfil?> ObterAsync(Guid leitor, Guid titular, CancellationToken ct)
    {
        var foto = await db.Database.SqlQuery<FotoHibrida>($"""
            SELECT f.TipoMime, f.Conteudo, f.ChaveNuvem, f.HashNuvem
            FROM usuarios.FotosPerfil f
            JOIN usuarios.Usuarios u ON u.UsuarioId = f.UsuarioId
            WHERE f.UsuarioId = {titular} AND u.StatusConta = 2 AND u.EmailConfirmado = 1
                AND ({leitor} = {titular} OR EXISTS (
                    SELECT 1 FROM vidas.Participantes leitor
                    JOIN vidas.Participantes titular ON titular.VidaId = leitor.VidaId
                    JOIN vidas.Vidas v ON v.VidaId = leitor.VidaId
                    WHERE leitor.UsuarioId = {leitor} AND titular.UsuarioId = {titular}
                        AND leitor.StatusParticipacao = 1 AND titular.StatusParticipacao = 1 AND v.StatusVida = 1))
            """).SingleOrDefaultAsync(ct);
        return foto is null ? null : new(foto.TipoMime,
            await ConteudoHibrido.LerAsync(foto.Conteudo, foto.ChaveNuvem, foto.HashNuvem, objetos, ct));
    }

    public async Task<StatusFotoPerfil> SalvarAsync(Guid usuario, byte[] conteudo, CancellationToken ct)
    {
        if (conteudo.Length > IFotoPerfil.LimiteBytes || IdentificarTipo(conteudo) is not { } mime)
            return Invalida;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return NaoEncontrado;
        var rota = $"/api/usuarios/{usuario:D}/foto";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.FotosPerfil SET TipoMime = {mime}, Conteudo = {conteudo}, ChaveNuvem = NULL, HashNuvem = NULL WHERE UsuarioId = {usuario};
            IF @@ROWCOUNT = 0
                INSERT usuarios.FotosPerfil (UsuarioId, TipoMime, Conteudo) VALUES ({usuario}, {mime}, {conteudo});
            UPDATE usuarios.Usuarios SET FotoPerfilUrl = {rota}, DataAlteracao = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario};
            """, ct);
        await tx.CommitAsync(ct);
        return Sucesso;
    }

    public async Task<StatusFotoPerfil> RemoverAsync(Guid usuario, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearUsuarioAsync(usuario, ct))
            return NaoEncontrado;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE usuarios.FotosPerfil WHERE UsuarioId = {usuario};
            UPDATE usuarios.Usuarios SET FotoPerfilUrl = NULL, DataAlteracao = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario} AND FotoPerfilUrl IS NOT NULL;
            """, ct);
        await tx.CommitAsync(ct);
        return Sucesso;
    }

    private Task<bool> BloquearUsuarioAsync(Guid usuario, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = {usuario} AND StatusConta = 2 AND EmailConfirmado = 1
            """).AnyAsync(ct);

    internal static string? IdentificarTipo(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 45 && bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) == 13 &&
            bytes.Slice(12, 4).SequenceEqual("IHDR"u8) &&
            bytes[^12..].SequenceEqual(new byte[] { 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 }) &&
            DimensoesValidas(BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]),
                BinaryPrimitives.ReadUInt32BigEndian(bytes[20..])))
            return "image/png";

        return JpegComDimensoesValidas(bytes) ? "image/jpeg" : null;
    }

    private static bool JpegComDimensoesValidas(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 13 || bytes[0] != 0xff || bytes[1] != 0xd8 || bytes[^2] != 0xff || bytes[^1] != 0xd9)
            return false;

        var posicao = 2;
        while (posicao + 3 < bytes.Length && bytes[posicao++] == 0xff)
        {
            var marcador = bytes[posicao++];
            if (marcador == 0xff)
            {
                posicao--;
                continue;
            }

            if (marcador is 0xda or 0xd9)
                return false;
            var tamanho = BinaryPrimitives.ReadUInt16BigEndian(bytes[posicao..]);
            if (tamanho < 2 || tamanho > bytes.Length - posicao)
                return false;
            if (marcador is 0xc0 or 0xc1 or 0xc2)
                return tamanho >= 8 && DimensoesValidas(BinaryPrimitives.ReadUInt16BigEndian(bytes[(posicao + 5)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(bytes[(posicao + 3)..]));
            posicao += tamanho;
        }
        return false;
    }

    private static bool DimensoesValidas(uint largura, uint altura)
        => largura is > 0 and <= 4096 && altura is > 0 and <= 4096;
}
