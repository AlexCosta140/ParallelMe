namespace ParallelMe.Application.DTOs.Usuarios;

public record CadastrarUsuarioRequest(
    string Nome,
    string Sobrenome,
    string Email,
    DateOnly DataNascimento,
    string Senha,
    IReadOnlyCollection<Guid> PoliticasAceitas,
    string Origem,
    string? VersaoAplicativo
);