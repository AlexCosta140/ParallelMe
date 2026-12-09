using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ParallelMe.Tests.Integration.Seguranca;

[ApiController]
[Route("api/testes-autorizacao")]
public sealed class AutorizacaoTesteController : ControllerBase
{
    // Utiliza a política padrão: exige pwd_change_only=false.
    [HttpGet("protegido")]
    [Authorize]
    public IActionResult Protegido()
    {
        return Ok(new { mensagem = "Acesso autorizado." });
    }

    // Utiliza a política específica de troca obrigatória de senha.
    [HttpGet("troca-senha")]
    [Authorize(Policy = "TrocaSenhaObrigatoria")]
    public IActionResult TrocaSenha()
    {
        return Ok(new { mensagem = "Acesso permitido para troca de senha." });
    }

    // Não possui [Authorize].
    // Deve ser protegido pela FallbackPolicy configurada na API.
    [HttpGet("fallback")]
    public IActionResult Fallback()
    {
        return Ok(new { mensagem = "Acesso autorizado pela política de fallback." });
    }
}