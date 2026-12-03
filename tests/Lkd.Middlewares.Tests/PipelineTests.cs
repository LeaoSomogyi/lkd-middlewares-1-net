using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lkd.Middlewares.Tests.Infrastructure;

namespace Lkd.Middlewares.Tests;

public sealed class PipelineTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string CorrelationHeader = "X-Correlation-Id";
    private const string ElapsedHeader = "X-Elapsed-Ms";

    [Fact]
    public async Task Health_returns_UP()
    {
        var client = factory.CreateClient();

        var health = await client.GetFromJsonAsync<HealthDto>("/health");

        Assert.Equal("UP", health?.Status);
    }

    [Fact]
    public async Task CorrelationId_is_generated_when_absent()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/pipeline/trace");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var header = Assert.Single(response.Headers.GetValues(CorrelationHeader));
        Assert.True(Guid.TryParse(header, out _), $"Esperava um UUID, veio '{header}'.");

        var trace = await response.Content.ReadFromJsonAsync<TraceDto>();
        Assert.Equal(header, trace?.CorrelationId);
    }

    [Fact]
    public async Task CorrelationId_is_propagated_when_present()
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/pipeline/trace");
        request.Headers.Add(CorrelationHeader, "lkd-test-123");

        var response = await client.SendAsync(request);

        Assert.Equal("lkd-test-123", Assert.Single(response.Headers.GetValues(CorrelationHeader)));
        var trace = await response.Content.ReadFromJsonAsync<TraceDto>();
        Assert.Equal("lkd-test-123", trace?.CorrelationId);
    }

    [Theory]
    [InlineData("tem espaco")]
    [InlineData("com\ttab")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")] // 70 chars
    public async Task Unsafe_correlationId_is_replaced_by_a_new_uuid(string unsafeValue)
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/pipeline/trace");
        request.Headers.TryAddWithoutValidation(CorrelationHeader, unsafeValue);

        var response = await client.SendAsync(request);

        var header = Assert.Single(response.Headers.GetValues(CorrelationHeader));
        Assert.NotEqual(unsafeValue, header);
        Assert.True(Guid.TryParse(header, out _), $"Esperava um UUID novo, veio '{header}'.");
    }

    [Fact]
    public async Task Elapsed_header_has_two_decimals_with_dot()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        var elapsed = Assert.Single(response.Headers.GetValues(ElapsedHeader));
        Assert.Matches(@"^\d+\.\d{2}$", elapsed);
    }

    [Fact]
    public async Task Trace_shows_pipeline_order()
    {
        var client = factory.CreateClient();

        var trace = await client.GetFromJsonAsync<TraceDto>("/api/pipeline/trace");

        Assert.NotNull(trace);
        Assert.Equal("aspnetcore-10", trace.Stack);
        Assert.Equal(
            new[]
            {
                "CorrelationIdMiddleware",
                "RequestTimingMiddleware",
                "Routing",
                "ApiKeyFilter(skipped: GET)",
                "PipelineController.Trace",
            },
            trace.Steps);
    }

    [Fact]
    public async Task Boom_returns_500_ProblemDetails_without_stack_trace()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/pipeline/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        // Os headers foram setados via Response.OnStarting, então sobrevivem ao Response.Clear()
        // que o ExceptionHandlerMiddleware faz antes de escrever o ProblemDetails.
        var correlationId = Assert.Single(response.Headers.GetValues(CorrelationHeader));
        Assert.Single(response.Headers.GetValues(ElapsedHeader));

        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("InvalidOperationException", raw);
        Assert.DoesNotContain("Boom!", raw);

        using var json = JsonDocument.Parse(raw);
        var root = json.RootElement;
        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.Equal("Internal Server Error", root.GetProperty("title").GetString());
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.6.1", root.GetProperty("type").GetString());
        Assert.Equal(
            "An unexpected error occurred. Use the correlationId to find the details in the logs.",
            root.GetProperty("detail").GetString());
        Assert.Equal("/api/pipeline/boom", root.GetProperty("instance").GetString());
        Assert.True(root.TryGetProperty("type", out _));
        Assert.True(root.TryGetProperty("detail", out _));
        Assert.Equal(correlationId, root.GetProperty("correlationId").GetString());
    }
}
