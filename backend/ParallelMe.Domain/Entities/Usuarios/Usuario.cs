
namespace ParallelMe.Domain.Entities.Usuarios;

public class Usuario
{
    public Guid UsuarioId { get; private set; }

    public string Nome { get; private set; } = string.Empty;

    public string Sobrenome { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string EmailNormalizado { get; private set; } = string.Empty;

    public DateOnly DataNascimento { get; private set; }

    public string? FotoPerfilUrl { get; private set; }

    public bool EmailConfirmado { get; private set; }

    public DateTime? DataConfirmacaoEmail { get; private set; }

    public StatusContaEnum StatusConta { get; private set; }

    public short FalhasLoginConsecutivas { get; private set; }

    public DateTime? BloqueadoAte { get; private set; }

    public DateTime DataAceiteTermos { get; private set; }

    public string VersaoTermosAceita { get; private set; } = string.Empty;

    public DateTime DataAceitePrivacidade { get; private set; }

    public string VersaoPrivacidadeAceita { get; private set; } = string.Empty;

    public DateTime DataCriacao { get; private set; }

    public DateTime? DataAlteracao { get; private set; }

    public DateTime? DataUltimoAcesso { get; private set; }

    public Credencial? Credencial { get; private set; }

    private Usuario()
    {
    }

    public static Usuario Criar(
        string nome,
        string sobrenome,
        string email,
        string emailNormalizado,
        DateOnly dataNascimento,
        string versaoTermos,
        DateTime dataAceiteTermos,
        string versaoPrivacidade,
        DateTime dataAceitePrivacidade,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash)
    {
        if (string.IsNullOrWhiteSpace(nome))
            throw new ArgumentException("O nome é obrigatório.");

        if (string.IsNullOrWhiteSpace(sobrenome))
            throw new ArgumentException("O sobrenome é obrigatório.");

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("O e-mail é obrigatório.");

        if (string.IsNullOrWhiteSpace(emailNormalizado))
            throw new ArgumentException("O e-mail normalizado é obrigatório.");

        if (dataNascimento == default)
            throw new ArgumentException("A data de nascimento é obrigatória.");

        if (string.IsNullOrWhiteSpace(versaoTermos))
            throw new ArgumentException("A versão dos termos é obrigatória.");

        if (string.IsNullOrWhiteSpace(versaoPrivacidade))
            throw new ArgumentException("A versão da política de privacidade é obrigatória.");

        if (dataAceiteTermos == default)
            throw new ArgumentException("A data de aceite dos termos é obrigatória.");

        if (dataAceitePrivacidade == default)
            throw new ArgumentException("A data de aceite da política de privacidade é obrigatória.");

        if (nome.Length > 100 || sobrenome.Length > 150)
            throw new ArgumentException("Nome ou sobrenome excede o tamanho permitido.");

        if (email.Length > 320 || emailNormalizado.Length > 320)
            throw new ArgumentException("E-mail excede o tamanho permitido.");

        if (versaoTermos.Length > 30 || versaoPrivacidade.Length > 30)
            throw new ArgumentException("A versão dos documentos excede o tamanho permitido.");

        var agora = DateTime.UtcNow;

        var usuarioId = Guid.NewGuid();

        var usuario = new Usuario
        {
            UsuarioId = usuarioId,
            Nome = nome.Trim(),
            Sobrenome = sobrenome.Trim(),
            Email = email.Trim(),
            EmailNormalizado = emailNormalizado.Trim(),
            DataNascimento = dataNascimento,
            EmailConfirmado = false,
            StatusConta = StatusContaEnum.PendenteConfirmacao,
            FalhasLoginConsecutivas = 0,
            DataAceiteTermos = dataAceiteTermos,
            VersaoTermosAceita = versaoTermos.Trim(),
            DataAceitePrivacidade = dataAceitePrivacidade,
            VersaoPrivacidadeAceita = versaoPrivacidade.Trim(),
            DataCriacao = agora
        };

        usuario.Credencial = Credencial.Criar(
            usuarioId,
            passwordHash,
            algoritmoHash,
            parametrosHash);

        return usuario;
    }
    
    public void ConfirmarEmail()
    {
        if (EmailConfirmado)
            throw new InvalidOperationException(
                "O e-mail já foi confirmado.");

        if (StatusConta != StatusContaEnum.PendenteConfirmacao)
            throw new InvalidOperationException(
                "A conta não está aguardando confirmação de e-mail.");

        EmailConfirmado = true;
        DataConfirmacaoEmail = DateTime.UtcNow;
        StatusConta = StatusContaEnum.Ativa;
        DataAlteracao = DateTime.UtcNow;
    }
    
}
