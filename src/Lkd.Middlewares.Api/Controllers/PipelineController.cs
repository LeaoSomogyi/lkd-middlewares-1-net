using Lkd.Middlewares.Api.Dtos;
using Lkd.Middlewares.Api.Pipeline;
using Microsoft.AspNetCore.Mvc;

namespace Lkd.Middlewares.Api.Controllers;

/// <summary>
/// Endpoints didáticos para ENXERGAR o pipeline.
/// </summary>
[ApiController]
[Route("api/pipeline")]
public sealed class PipelineController : ControllerBase
{
    public const string StackName = "aspnetcore-10";

    /// <summary>
    /// Devolve a lista de peças por onde a requisição passou, na ordem em que executaram.
    /// Esperado: CorrelationIdMiddleware → RequestTimingMiddleware → Routing →
    /// ApiKeyFilter(skipped: GET) → PipelineController.Trace.
    /// </summary>
    [HttpGet("trace")]
    public ActionResult<PipelineTraceResponse> Trace()
    {
        PipelineTrace.Add(HttpContext, $"{nameof(PipelineController)}.{nameof(Trace)}");

        var correlationId = CorrelationIdMiddleware.GetCorrelationId(HttpContext) ?? string.Empty;

        return Ok(new PipelineTraceResponse(correlationId, StackName, PipelineTrace.Get(HttpContext)));
    }

    /// <summary>
    /// Lança uma exceção NÃO tratada. Quem responde é o <see cref="GlobalExceptionHandler"/>:
    /// 500 + ProblemDetails, sem stack trace, com o correlationId.
    /// </summary>
    [HttpGet("boom")]
    public IActionResult Boom() =>
        throw new InvalidOperationException("Boom! Exceção proposital para demonstrar o tratamento global.");
}
