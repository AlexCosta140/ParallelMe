
using apiParallelMe.Controllers;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Tests.Controllers;

public class UsuariosControllerTests
{
    [Fact]
    public async Task Cadastrar_ComCadastroNovo_DeveRetornar202EAMensagemPadrao()
    {
        var service = new CadastroUsuarioServiceFake();
        var controller = new UsuariosController(service);

        var resultado = await controller.Cadastrar(
            CriarRequest(),
            CancellationToken.None);

        var resposta = Assert.IsType<AcceptedResult>(resultado);

        Assert.Equal(202, resposta.StatusCode);

        var conteudo = Assert.IsType<CadastrarUsuarioResponse>(
            resposta.Value);

        Assert.Equal(
            CadastrarUsuarioResponse.MensagemPadrao,
            conteudo.Mensagem);
    }

    [Fact]
    public async Task Cadastrar_ComEmailJaCadastrado_DeveRetornar202EAMesmaMensagem()
    {
        var service = new CadastroUsuarioServiceFake
        {
            SimularEmailJaCadastrado = true
        };

        var controller = new UsuariosController(service);

        var resultado = await controller.Cadastrar(
            CriarRequest(),
            CancellationToken.None);

        var resposta = Assert.IsType<AcceptedResult>(resultado);

        Assert.Equal(202, resposta.StatusCode);

        var conteudo = Assert.IsType<CadastrarUsuarioResponse>(
            resposta.Value);

        Assert.Equal(
            CadastrarUsuarioResponse.MensagemPadrao,
            conteudo.Mensagem);
    }

    [Fact]
    public async Task Cadastrar_ComCadastroNovoEEmailExistente_DeveRetornarRespostasIdenticas()
    {
        var controllerCadastroNovo = new UsuariosController(
            new CadastroUsuarioServiceFake());

        var controllerEmailExistente = new UsuariosController(
            new CadastroUsuarioServiceFake
            {
                SimularEmailJaCadastrado = true
            });

        var resultadoCadastroNovo =
            await controllerCadastroNovo.Cadastrar(
                CriarRequest(),
                CancellationToken.None);

        var resultadoEmailExistente =
            await controllerEmailExistente.Cadastrar(
                CriarRequest(),
                CancellationToken.None);

        var respostaCadastroNovo =
            Assert.IsType<AcceptedResult>(resultadoCadastroNovo);

        var respostaEmailExistente =
            Assert.IsType<AcceptedResult>(resultadoEmailExistente);

        Assert.Equal(
            respostaCadastroNovo.StatusCode,
            respostaEmailExistente.StatusCode);

        var conteudoCadastroNovo =
            Assert.IsType<CadastrarUsuarioResponse>(
                respostaCadastroNovo.Value);

        var conteudoEmailExistente =
            Assert.IsType<CadastrarUsuarioResponse>(
                respostaEmailExistente.Value);

        Assert.Equal(
            conteudoCadastroNovo.Mensagem,
            conteudoEmailExistente.Mensagem);
    }

    private static CadastrarUsuarioRequest CriarRequest()
    {
        return new CadastrarUsuarioRequest(
            Nome: "João",
            Sobrenome: "Silva",
            Email: "joao.teste@example.com",
            DataNascimento: new DateOnly(1990, 5, 10),
            Senha: "SenhaForte123!",
            PoliticasAceitas: [Guid.NewGuid()],
            Origem: "WEB",
            VersaoAplicativo: "1.0.0");
    }

    private sealed class CadastroUsuarioServiceFake
        : ICadastroUsuarioService
    {
        public bool SimularEmailJaCadastrado { get; set; }

        public Task<CadastrarUsuarioResponse> CadastrarAsync(
            CadastrarUsuarioRequest request,
            CancellationToken cancellationToken = default)
        {
            if (SimularEmailJaCadastrado)
            {
                throw new EmailJaCadastradoException();
            }

            return Task.FromResult(
                new CadastrarUsuarioResponse(
                    CadastrarUsuarioResponse.MensagemPadrao));
        }
    }
}
