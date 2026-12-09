namespace ParallelMe.Application.DTOs.Usuarios;

public record CadastrarUsuarioResponse(
    string Mensagem)
{
    public const string MensagemPadrao =
        "Se os dados informados permitirem a conclusão do cadastro, você receberá as próximas orientações.";
}