using System.Security.Cryptography;
using System.Text;
using Lkd.Middlewares.Api.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Peça 3 do pipeline — API Key nas operações de escrita.
/// É um <b>filtro do MVC</b> (<see cref="IAsyncActionFilter"/>), não um middleware: roda DEPOIS do
/// roteamento, já sabendo qual controller/action vai executar e com acesso aos metadados dela.
/// É o equivalente ao <c>HandlerInterceptor.preHandle</c> do Spring MVC.
/// </summary>
/// <remarks>
/// <para>
/// Pegadinha de ORDEM (diferença INTENCIONAL em relação ao Java): o <c>[ApiController]</c> injeta o
/// <c>ModelStateInvalidFilter</c> (action filter com <c>Order = -2000</c>). Este filtro fica com o
/// Order padrão (0), então roda DEPOIS dele: um POST SEM chave e com corpo inválido recebe <b>400</b>
/// (no Spring, o interceptor roda antes do binding e devolve <b>401</b>). Para inverter bastaria
/// <c>options.Filters.AddService&lt;ApiKeyFilter&gt;(order: -5000)</c> — ver README, "Pegadinhas".
/// </para>
/// <para>
/// Em produção, o lugar "certo" para autenticação seria um AuthenticationHandler + <c>[Authorize]</c>
/// (ou um <c>IAuthorizationFilter</c>, que roda antes até do model binding). Aqui usamos action filter
/// de propósito, para mostrar o paralelo Interceptor ↔ Filter.
/// </para>
/// </remarks>
public sealed class ApiKeyFilter(
    IOptions<AppOptions> options,
    ProblemDetailsFactory problemDetailsFactory,
    ILogger<ApiKeyFilter> logger) : IAsyncActionFilter
{
    public const string HeaderName = "X-Api-Key";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;

        var requiresApiKey = context.ActionDescriptor.EndpointMetadata
            .OfType<RequireApiKeyAttribute>()
            .Any();

        if (!requiresApiKey)
        {
            // Mesmo padrão de label do Java: "ApiKeyInterceptor(skipped: GET)".
            PipelineTrace.Add(httpContext, $"{nameof(ApiKeyFilter)}(skipped: {httpContext.Request.Method})");
            await next();
            return;
        }

        var provided = httpContext.Request.Headers[HeaderName].FirstOrDefault();

        if (string.IsNullOrEmpty(provided) || !IsValid(provided, options.Value.ApiKey))
        {
            PipelineTrace.Add(httpContext, $"{nameof(ApiKeyFilter)}(rejected)");
            logger.LogWarning(
                "API key ausente ou inválida para {Method} {Path}",
                httpContext.Request.Method,
                httpContext.Request.Path.Value);

            // Curto-circuito: setar context.Result e NÃO chamar next() => a action não executa.
            // O ProblemDetailsFactory aplica o CustomizeProblemDetails (correlationId, instance).
            var problem = problemDetailsFactory.CreateProblemDetails(
                httpContext,
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                type: ProblemTypes.Unauthorized,
                detail: string.IsNullOrEmpty(provided)
                    ? $"Missing {HeaderName} header."
                    : $"Invalid {HeaderName} header.");

            context.Result = new ObjectResult(problem)
            {
                StatusCode = StatusCodes.Status401Unauthorized,
                ContentTypes = { "application/problem+json" },
            };
            return;
        }

        PipelineTrace.Add(httpContext, $"{nameof(ApiKeyFilter)}(ok)");
        await next();
    }

    /// <summary>Comparação em tempo constante (evita timing attack na comparação da chave).</summary>
    private static bool IsValid(string? provided, string expected)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(expected));
    }
}
