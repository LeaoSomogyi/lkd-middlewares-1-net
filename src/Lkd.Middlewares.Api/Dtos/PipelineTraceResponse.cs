namespace Lkd.Middlewares.Api.Dtos;

/// <summary>
/// Resposta de <c>GET /api/pipeline/trace</c>: mostra, em ordem, cada peça do pipeline
/// por onde a requisição passou.
/// </summary>
public sealed record PipelineTraceResponse(
    string CorrelationId,
    string Stack,
    IReadOnlyList<string> Steps);
