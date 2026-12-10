namespace ParallelMe.Application.DTOs.Vidas;

public sealed record AnexoHistoria(Guid ArquivoId, string NomeOriginal, long TamanhoBytes, DateTime DataUpload);

public sealed record ConteudoAnexoHistoria(string NomeOriginal, byte[] Conteudo);

public enum ResultadoAnexoHistoria { Sucesso, NaoEncontrado, Proibido, ArquivoInvalido, CotaInsuficiente, Conflito, PrazoExpirado }

public sealed record AnexoHistoriaLixeira(Guid ArquivoId, string NomeOriginal, long TamanhoBytes,
    DateTime DataExclusao, DateTime DataLimiteRestauracao);
