using System.Diagnostics;
using System.Globalization;

namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Peça 2 do pipeline — Request logging / timing.
/// Mede o tempo com <see cref="Stopwatch"/>, loga <c>METHOD PATH -> STATUS em X ms</c> e
/// adiciona o header <c>X-Elapsed-Ms</c>.
/// </summary>
/// <remarks>
/// A pegadinha: em ASP.NET Core a resposta é <b>streaming</b>. Quando o controller escreve o JSON,
/// os headers já foram enviados ("response has started") e não dá mais para adicionar
/// <c>X-Elapsed-Ms</c> DEPOIS do <c>await next(context)</c> — dá <c>InvalidOperationException</c>.
/// A solução idiomática é <c>Response.OnStarting(...)</c>: o callback roda no último instante
/// antes de os headers saírem. Consequência: o header mede o tempo até o início da resposta
/// (headers prontos), enquanto o log mede o tempo total.
///
/// No Spring MVC o problema é o mesmo (response "committed") e a solução lá é bufferizar o corpo
/// com <c>ContentCachingResponseWrapper</c> — custa memória, mas permite setar o header no fim.
/// </remarks>
public sealed class RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
{
    public const string HeaderName = "X-Elapsed-Ms";

    public async Task InvokeAsync(HttpContext context)
    {
        PipelineTrace.Add(context, nameof(RequestTimingMiddleware));

        var startTimestamp = Stopwatch.GetTimestamp();

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = FormatMs(Stopwatch.GetElapsedTime(startTimestamp));
            return Task.CompletedTask;
        });

        try
        {
            await next(context);

            logger.LogInformation(
                "{Method} {Path} -> {StatusCode} em {ElapsedMs} ms",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.StatusCode,
                FormatMs(Stopwatch.GetElapsedTime(startTimestamp)));
        }
        catch (Exception ex)
        {
            // Aqui o status ainda NÃO é o final: quem decide (404, 500...) é o ExceptionHandler,
            // que está por fora deste middleware. Logamos com honestidade e propagamos.
            logger.LogInformation(
                "{Method} {Path} -> exceção {ExceptionType} em {ElapsedMs} ms (status final definido pelo ExceptionHandler)",
                context.Request.Method,
                context.Request.Path.Value,
                ex.GetType().Name,
                FormatMs(Stopwatch.GetElapsedTime(startTimestamp)));
            throw;
        }
    }

    private static string FormatMs(TimeSpan elapsed) =>
        elapsed.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture); // ex.: "12.48" (ponto, 2 casas — igual ao Java)
}
