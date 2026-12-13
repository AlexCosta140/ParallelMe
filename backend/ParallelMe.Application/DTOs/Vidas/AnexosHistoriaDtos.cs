namespace ParallelMe.Application.DTOs.Vidas;

public sealed record AnexoHistoria(Guid ArquivoId, string NomeOriginal, long TamanhoBytes, DateTime DataUpload, bool Capa = false);

public sealed record ConteudoAnexoHistoria(string NomeOriginal, byte[] Conteudo);

public enum ResultadoAnexoHistoria { Sucesso, NaoEncontrado, Proibido, ArquivoInvalido, CotaInsuficiente, Conflito, PrazoExpirado }

public sealed record AnexoHistoriaLixeira(Guid ArquivoId, string NomeOriginal, long TamanhoBytes,
    DateTime DataExclusao, DateTime DataLimiteRestauracao);

public sealed record CapaHistoria(byte[] Conteudo, string ContentType);
