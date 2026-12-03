using System.Text.RegularExpressions;

namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Peça 1 do pipeline — Correlation Id.
/// <list type="bullet">
///   <item>Lê <c>X-Correlation-Id</c>; se ausente ou fora de <c>^[A-Za-z0-9._-]{1,64}$</c>, gera um UUID
///   (sanitização contra log injection — mesma regra do repo Java).</item>
///   <item>Guarda em <c>HttpContext.Items</c> (ProblemDetails e controllers leem dali).</item>
///   <item>Abre um <i>logging scope</i> — o equivalente do <c>MDC</c> do SLF4J.</item>
///   <item>Devolve o header na resposta via <c>Response.OnStarting</c>.</item>
/// </list>
/// </summary>
/// <remarks>
/// Middleware "convencional": classe com construtor recebendo <see cref="RequestDelegate"/> e
/// método <c>InvokeAsync(HttpContext)</c>. É instanciado UMA vez (singleton de fato) — por isso
/// só recebe dependências singleton no construtor; dependências scoped iriam como parâmetro extra
/// do <c>InvokeAsync</c>.
///
/// Por que <c>OnStarting</c> e não <c>Response.Headers[...] = id</c> antes do <c>next</c>?
/// Porque se algo lá dentro lançar exceção, o <c>ExceptionHandlerMiddleware</c> (que está POR FORA)
/// chama <c>Response.Clear()</c> — e isso apaga os headers já setados. Callbacks de
/// <c>OnStarting</c> NÃO são apagados: rodam logo antes do primeiro byte ir para o cliente,
/// inclusive na resposta 500.
/// </remarks>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string ItemKey = "correlationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context.Request.Headers[HeaderName].FirstOrDefault());

        context.Items[ItemKey] = correlationId;
        PipelineTrace.Add(context, nameof(CorrelationIdMiddleware));

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Todo log emitido "dentro" deste using (inclusive nos controllers/services) carrega o
        // CorrelationId — desde que o console logger esteja com IncludeScopes = true (ver Program.cs).
        using (logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            await next(context);
        }
    }

    /// <summary>Lê o correlation id que este middleware guardou em <c>HttpContext.Items</c>.</summary>
    public static string? GetCorrelationId(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) ? value as string : null;

    private static string ResolveCorrelationId(string? incoming) =>
        incoming is not null && SafeCorrelationId().IsMatch(incoming)
            ? incoming
            : Guid.NewGuid().ToString(); // UUID v4 "d" (com hífens, minúsculo) — mesmo formato do UUID.randomUUID() do Java

    /// <summary>
    /// Regex gerada em tempo de COMPILAÇÃO (source generator, .NET 7+): sem custo de parse/compilação
    /// em runtime e amigável a AOT. Curiosidade boa para o post.
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}\z")] // \z (e não $): $ aceitaria um "\n" no fim; \z = fim absoluto, como o matches() do Java
    private static partial Regex SafeCorrelationId();
}
