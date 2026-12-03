using Lkd.Middlewares.Api.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Peça 4 do pipeline — tratamento global de exceções → ProblemDetails (RFC 9457).
/// Equivalente ao <c>@RestControllerAdvice</c> + <c>@ExceptionHandler</c> do Spring.
/// </summary>
/// <remarks>
/// <para>
/// Quem chama este handler é o <c>ExceptionHandlerMiddleware</c> (<c>app.UseExceptionHandler()</c>),
/// o PRIMEIRO middleware do pipeline. Quando ele é acionado, a exceção já "subiu" por todos os
/// middlewares internos — inclusive o <see cref="CorrelationIdMiddleware"/>, cujo logging scope JÁ FOI
/// FECHADO. Por isso reabrimos o scope aqui, lendo o correlation id de <c>HttpContext.Items</c>.
/// </para>
/// <para>
/// <c>IExceptionHandler</c> é registrado como <b>singleton</b> (<c>AddExceptionHandler&lt;T&gt;</c>):
/// não injete serviços scoped no construtor.
/// </para>
/// <para>
/// .NET 10: quando um <c>IExceptionHandler</c> retorna <c>true</c>, o middleware deixa de emitir o
/// log/diagnóstico padrão da exceção — então o log é responsabilidade nossa (feito abaixo).
/// </para>
/// </remarks>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var correlationId = CorrelationIdMiddleware.GetCorrelationId(httpContext);

        using (logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            var problem = exception switch
            {
                ProductNotFoundException notFound => new ProblemDetails
                {
                    Type = ProblemTypes.NotFound,
                    Status = StatusCodes.Status404NotFound,
                    Title = "Product not found",
                    Detail = notFound.Message,
                },
                _ => new ProblemDetails
                {
                    Type = ProblemTypes.InternalServerError,
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Internal Server Error",
                    // Nunca vazar stack trace / mensagem interna para o cliente.
                    Detail = "An unexpected error occurred. Use the correlationId to find the details in the logs.",
                },
            };

            if (problem.Status == StatusCodes.Status500InternalServerError)
            {
                logger.LogError(exception, "Exceção não tratada em {Method} {Path}",
                    httpContext.Request.Method, httpContext.Request.Path.Value);
            }
            else
            {
                logger.LogWarning("{ExceptionType}: {Message}", exception.GetType().Name, exception.Message);
            }

            httpContext.Response.StatusCode = problem.Status!.Value;

            // O IProblemDetailsService escreve application/problem+json e aplica o
            // CustomizeProblemDetails (correlationId, instance) configurado no Program.cs.
            return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problem,
                Exception = exception,
            });
        }
    }
}
