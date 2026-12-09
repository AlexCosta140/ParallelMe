namespace ParallelMe.Application.DTOs.Usuarios;
public record PerfilUsuarioResponse(Guid UsuarioId, string Nome, string Sobrenome, string Email, DateOnly DataNascimento, string? FotoPerfilUrl, bool EmailConfirmado, DateTime DataCriacao);
