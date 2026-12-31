using System.Net;
using System.Net.Mail;
using System.Text;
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
        var nomeRemetente = configuracao["ConfirmacaoEmail:Smtp:NomeRemetente"] ?? "Equipe ParallelMe";
        var remetente = new MailAddress(configuracao["ConfirmacaoEmail:Smtp:Remetente"]!, nomeRemetente, Encoding.UTF8);
        var porta = int.TryParse(configuracao["ConfirmacaoEmail:Smtp:Porta"], out var configurada) ? configurada : 587;
        using var smtp = new SmtpClient(host, porta) { EnableSsl = true, UseDefaultCredentials = false };
        var usuario = configuracao["ConfirmacaoEmail:Smtp:Usuario"];
        if (!string.IsNullOrEmpty(usuario))
            smtp.Credentials = new NetworkCredential(usuario, configuracao["ConfirmacaoEmail:Smtp:Senha"]);

        using var email = new MailMessage(remetente, new MailAddress(destino))
        {
            Subject = assunto,
            SubjectEncoding = Encoding.UTF8,
            Body = corpo,
            BodyEncoding = Encoding.UTF8
        };
        email.Headers.Add("Message-ID", $"<{Guid.NewGuid():N}@{remetente.Host}>");
        email.AlternateViews.Add(AlternateView.CreateAlternateViewFromString($"""
            <!doctype html>
            <html lang="pt-BR">
            <body style="margin:0;background:#eef1f8;font-family:Arial,sans-serif;color:#17223b">
              <div style="max-width:600px;margin:24px auto;background:#ffffff">
                <div style="background:#101a35;color:#ffffff;padding:24px;font-size:24px;font-weight:bold">
                  ParallelMe
                </div>
                <div style="padding:24px">
                  <h1 style="font-size:20px">{WebUtility.HtmlEncode(assunto)}</h1>
                  <div style="font-size:16px;line-height:1.6;white-space:pre-wrap">{WebUtility.HtmlEncode(corpo)}</div>
                </div>
              </div>
            </body>
            </html>
            """, Encoding.UTF8, "text/html"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await smtp.SendMailAsync(email, timeout.Token);
    }
}



// using System.Net;
// using System.Net.Mail;
// using Microsoft.Extensions.Configuration;
//
// namespace ParallelMe.Infrastructure.Repositories.Usuarios;
//
// public interface ITransporteEmailTransacional
// {
//     Task EnviarAsync(string destino, string assunto, string corpo, CancellationToken ct);
// }
//
// public sealed class TransporteEmailTransacional(IConfiguration configuracao) : ITransporteEmailTransacional
// {
//     public async Task EnviarAsync(string destino, string assunto, string corpo, CancellationToken ct)
//     {
//         var host = configuracao["ConfirmacaoEmail:Smtp:Host"]!;
//         var remetente = new MailAddress(configuracao["ConfirmacaoEmail:Smtp:Remetente"]!);
//         var porta = int.TryParse(configuracao["ConfirmacaoEmail:Smtp:Porta"], out var configurada) ? configurada : 587;
//         using var smtp = new SmtpClient(host, porta) { EnableSsl = true };
//         var usuario = configuracao["ConfirmacaoEmail:Smtp:Usuario"];
//         if (!string.IsNullOrEmpty(usuario))
//             smtp.Credentials = new NetworkCredential(usuario, configuracao["ConfirmacaoEmail:Smtp:Senha"]);
//
//         using var email = new MailMessage(remetente, new MailAddress(destino)) { Subject = assunto, Body = corpo };
//         using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
//         timeout.CancelAfter(TimeSpan.FromSeconds(20));
//         await smtp.SendMailAsync(email, timeout.Token);
//     }
// }
