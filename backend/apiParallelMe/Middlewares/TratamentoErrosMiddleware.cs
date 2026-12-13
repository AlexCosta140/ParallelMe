using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Exceptions;

namespace apiParallelMe.Middlewares;

public class TratamentoErrosMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TratamentoErrosMiddleware> _logger;

    public TratamentoErrosMiddleware(
        RequestDelegate next,
        ILogger<TratamentoErrosMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException)
            when (context.RequestAborted.IsCancellationRequested)
        {
            // O cliente encerrou a requisição.
            // Não é um erro interno da aplicação.
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Erro ao processar a requisição {Method} {Path}.",
                context.Request.Method,
                context.Request.Path);

            if (context.Response.HasStarted)
                throw;

            var (status, titulo, detalhe) = exception switch
            {
                DadosInvalidosException =>
                    (
                        StatusCodes.Status400BadRequest,
                        "Dados inválidos",
                        exception.Message
                    ),

                AlteracaoSenhaConcorrenteException =>
                    (
                        StatusCodes.Status409Conflict,
                        "Credencial alterada",
                        "Autentique-se novamente antes de tentar alterar a senha."
                    ),

                PoliticasObrigatoriasIndisponiveisException or VerificacaoSenhaIndisponivelException or
                ParametroSistemaIndisponivelException or HistoricoSenhaIndisponivelException =>
                    (
                        StatusCodes.Status503ServiceUnavailable,
                        "Serviço indisponível",
                        "Não foi possível concluir a operação neste momento."
                    ),

                _ =>
                    (
                        StatusCodes.Status500InternalServerError,
                        "Erro interno",
                        "Ocorreu um erro inesperado. Tente novamente."
                    )
            };

            context.Response.Clear();
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["Pragma"] = "no-cache";
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";

            var problema = new ProblemDetails
            {
                Status = status,
                Title = titulo,
                Detail = detalhe,
                Instance = context.Request.Path
            };

            await context.Response.WriteAsJsonAsync(
                problema,
                options: null,
                contentType: "application/problem+json",
                cancellationToken: context.RequestAborted);
        }
    }
}