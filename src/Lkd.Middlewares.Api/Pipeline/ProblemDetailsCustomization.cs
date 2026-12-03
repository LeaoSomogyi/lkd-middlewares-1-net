namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Ponto ÚNICO que enriquece todo ProblemDetails da aplicação — seja o 404/500 do
/// <see cref="GlobalExceptionHandler"/>, o 401 do <see cref="ApiKeyFilter"/> ou o 400 de validação
/// gerado pelo <c>[ApiController]</c> (o <c>ProblemDetailsFactory</c> padrão também chama este callback).
/// </summary>
public static class ProblemDetailsCustomization
{
    public static void Apply(ProblemDetailsContext context)
    {
        var httpContext = context.HttpContext;
        var problem = context.ProblemDetails;

        // Sempre o path da requisição (mesmo critério do ProblemDetail do Spring).
        problem.Instance = httpContext.Request.Path.Value;

        // 400 do [ApiController]: o framework já preenche type/title/errors; só falta o detail
        // (mesmo texto do repo Java).
        if (problem is HttpValidationProblemDetails && problem.Detail is null)
        {
            problem.Detail = ProblemTypes.ValidationDetail;
        }

        var correlationId = CorrelationIdMiddleware.GetCorrelationId(httpContext);
        if (correlationId is not null)
        {
            problem.Extensions["correlationId"] = correlationId;
        }
    }
}
