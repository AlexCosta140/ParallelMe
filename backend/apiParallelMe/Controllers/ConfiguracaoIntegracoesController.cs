using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/integracoes")]
public sealed class ConfiguracaoIntegracoesController(ParallelMeDbContext db, IConfiguration config) : ControllerBase
{
    [HttpGet("configuracao")]
    public async Task<ActionResult<IReadOnlyList<ConfiguracaoIntegracao>>> Obter(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        const string permissao = "SISTEMA.CONSULTAR_PARAMETROS";
        var autorizado = await db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({usuario}, {permissao})
            """).AnyAsync(ct);
        if (!autorizado)
            return Forbid();

        return Ok(new ConfiguracaoIntegracao[]
        {
            Descrever("GOOGLE", null, "IdentidadesExternas:Google:ClientId"),
            Descrever("APPLE", null, "IdentidadesExternas:Apple:ClientId"),
            Descrever("SMTP", null, "ConfirmacaoEmail:Smtp:Host", "ConfirmacaoEmail:Smtp:Remetente",
                "ConfirmacaoEmail:ChaveHmac", "ConfirmacaoEmail:ChaveOutbox"),
            Descrever("FCM", config.GetValue<bool>("Push:Habilitado"), "Push:Projeto",
                "Push:EmailContaServico", "Push:ChavePrivadaPem", "Push:ChaveCifragem"),
            Descrever("AZURE_BLOB", null, "Armazenamento:Nuvem:ContainerUrl")
        });
    }

    private ConfiguracaoIntegracao Descrever(string integracao, bool? habilitada, params string[] chaves)
    {
        var ausentes = chaves.Where(chave => string.IsNullOrWhiteSpace(config[chave])).ToArray();
        return new(integracao, habilitada, ausentes);
    }

    public sealed record ConfiguracaoIntegracao(string Integracao, bool? HabilitadaExplicitamente,
        IReadOnlyList<string> ChavesBasicasAusentes);
}
