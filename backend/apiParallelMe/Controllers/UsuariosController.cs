using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;

namespace apiParallelMe.Controllers;

[ApiController]
[Route("api/usuarios")]
public class UsuariosController : ControllerBase
{
    private readonly ICadastroUsuarioService _cadastroUsuarioService;

    public UsuariosController(
        ICadastroUsuarioService cadastroUsuarioService)
    {
        _cadastroUsuarioService = cadastroUsuarioService;
    }

    [AllowAnonymous]
    [EnableRateLimiting("CadastroUsuario")]
    [HttpPost("cadastro")]
    [ProducesResponseType(
        typeof(CadastrarUsuarioResponse),
        StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Cadastrar(
        [FromBody] CadastrarUsuarioRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var resultado = await _cadastroUsuarioService.CadastrarAsync(
                request,
                cancellationToken);

            return Accepted(resultado);
        }
        catch (EmailJaCadastradoException)
        {
            var resultado = new CadastrarUsuarioResponse(
                CadastrarUsuarioResponse.MensagemPadrao);

            return Accepted(resultado);
        }
    }
}