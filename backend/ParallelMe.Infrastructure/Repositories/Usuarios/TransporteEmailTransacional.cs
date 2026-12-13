using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public interface ITransporteEmailTransacional
{
    Task EnviarAsync(string destino, string assunto, string corpo, CancellationToken ct);
}

public sealed class TransporteEmailTransacional(IConfiguration configuracao) : ITransporteEmailTransacional
{
    public async Task EnviarAsync(string destino, string assunto, string corpo, CancellationToken ct)
    {
        var host = configuracao["ConfirmacaoEmail:Smtp:Host"]!;
        var remetente = new MailAddress(configuracao["ConfirmacaoEmail:Smtp:Remetente"]!);
        var porta = int.TryParse(configuracao["ConfirmacaoEmail:Smtp:Porta"], out var configurada) ? configurada : 587;
        using var smtp = new SmtpClient(host, porta) { EnableSsl = true };
        var usuario = configuracao["ConfirmacaoEmail:Smtp:Usuario"];
        if (!string.IsNullOrEmpty(usuario))
            smtp.Credentials = new NetworkCredential(usuario, configuracao["ConfirmacaoEmail:Smtp:Senha"]);

        using var email = new MailMessage(remetente, new MailAddress(destino)) { Subject = assunto, Body = corpo };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await smtp.SendMailAsync(email, timeout.Token);
    }
}
