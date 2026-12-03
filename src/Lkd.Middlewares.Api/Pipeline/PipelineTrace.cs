namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Cada peça do pipeline registra sua passagem em <c>HttpContext.Items["pipeline.trace"]</c>
/// (o equivalente do <c>request.setAttribute(...)</c> do Servlet). O endpoint
/// <c>GET /api/pipeline/trace</c> devolve essa lista — a ordem de execução fica VISÍVEL.
/// </summary>
public static class PipelineTrace
{
    public const string ItemKey = "pipeline.trace";

    public static void Add(HttpContext context, string step)
    {
        if (context.Items.TryGetValue(ItemKey, out var value) && value is List<string> steps)
        {
            steps.Add(step);
            return;
        }

        context.Items[ItemKey] = new List<string> { step };
    }

    public static IReadOnlyList<string> Get(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) && value is List<string> steps
            ? steps.ToArray()
            : Array.Empty<string>();
}
