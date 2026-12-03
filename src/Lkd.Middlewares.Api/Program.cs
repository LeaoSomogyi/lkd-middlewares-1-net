using Lkd.Middlewares.Api.Configuration;
using Lkd.Middlewares.Api.Pipeline;
using Lkd.Middlewares.Api.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------------------------
// Logging: IncludeScopes = true faz o "CorrelationId:..." aberto pelo CorrelationIdMiddleware
// (logger.BeginScope) aparecer em TODA linha de log da requisição — o equivalente do %X{...} do MDC.
// ---------------------------------------------------------------------------------------------
builder.Logging.AddSimpleConsole(options =>
{
    options.IncludeScopes = true;
    options.SingleLine = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z' ";
});

// ---------------------------------------------------------------------------------------------
// Services (DI)
// ---------------------------------------------------------------------------------------------
builder.Services.AddControllers(options =>
{
    // Filtro GLOBAL do MVC (vale para toda action). Ele só cobra a chave onde houver [RequireApiKey].
    // Order padrão (0) => roda DEPOIS do ModelStateInvalidFilter do [ApiController] (Order -2000):
    // POST sem chave + corpo inválido = 400 aqui, 401 no Spring. Diferença INTENCIONAL, explicada no
    // README. Para inverter: options.Filters.AddService<ApiKeyFilter>(order: -5000);
    options.Filters.AddService<ApiKeyFilter>();

    // Faz os erros de validação usarem o nome JSON da propriedade ("name") e não o C# ("Name"),
    // deixando o "errors" do ProblemDetails igual ao do Spring.
    options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
});
builder.Services.AddScoped<ApiKeyFilter>();

// ProblemDetails (RFC 9457) para tudo: exceções, 401 e 400 de validação.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsCustomization.Apply);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);

// OpenAPI nativo (Microsoft.AspNetCore.OpenApi): título, esquema ApiKey e exemplos via transformers.
builder.Services.AddLkdOpenApi();

builder.Services.AddMongo(builder.Configuration);
builder.Services.AddScoped<IProductService, ProductService>();

var app = builder.Build();

// ---------------------------------------------------------------------------------------------
// PIPELINE — a ORDEM DE REGISTRO É A ORDEM DE EXECUÇÃO (na ida) e a inversa (na volta).
// Cada Use* "embrulha" tudo o que vem depois dele, como bonecas russas.
// ---------------------------------------------------------------------------------------------

// 1) PRIMEIRO de todos: o ExceptionHandler "embrulha" o resto do pipeline. Qualquer exceção lançada
//    por um middleware abaixo, por um filtro ou por um controller sobe até aqui e vira ProblemDetails
//    via GlobalExceptionHandler. Se ele viesse depois do CorrelationIdMiddleware, uma exceção naquele
//    middleware escaparia sem tratamento.
app.UseExceptionHandler();

// 2) Correlation Id: logo no início, para que TODO o resto (inclusive os logs do timing) já tenha o id.
app.UseMiddleware<CorrelationIdMiddleware>();

// 3) Timing/logging: por fora do roteamento e do MVC, mede o custo de tudo que vem depois.
app.UseMiddleware<RequestTimingMiddleware>();

// Swagger UI em /swagger: só arquivos estáticos. Responde e CURTO-CIRCUITA aqui (não chega ao
// roteamento nem ao MVC); por estar depois das peças 2 e 3, também ganha correlation id e timing.
// Habilitado em todos os ambientes porque este é um projeto de estudo.
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "v1");
    options.RoutePrefix = "swagger";
});

// 4) Roteamento: escolhe o endpoint (controller/action). A partir daqui HttpContext.GetEndpoint()
//    já não é null — um middleware registrado abaixo poderia ler metadados do endpoint
//    (ex.: [RequireApiKey]) ANTES de o controller executar. É isso que UseAuthorization faz.
//    Detalhe: se você NÃO chamar UseRouting(), o WebApplication o adiciona sozinho no INÍCIO do
//    pipeline — chamar explicitamente é o que nos dá controle da posição.
app.UseRouting();

// Marcador didático para o /api/pipeline/trace: prova que o roteamento rodou antes do MVC.
app.Use(async (context, next) =>
{
    PipelineTrace.Add(context, "Routing");
    await next(context);
});

// 5) Endpoints MVC. Dentro do MVC há um SEGUNDO pipeline, o de filtros:
//    Authorization → Resource → [model binding] → Action (ApiKeyFilter, ModelStateInvalidFilter)
//    → Controller → Exception filters → Result filters.
app.MapControllers();

// Documento OpenAPI em /openapi/v1.json. É um endpoint de infraestrutura (não é Minimal API de
// negócio) e, por não passar pelo MVC, o ApiKeyFilter nem é chamado para ele.
app.MapOpenApi();

app.Run();

/// <summary>
/// Expõe a classe Program (gerada pelos top-level statements) para o
/// <c>WebApplicationFactory&lt;Program&gt;</c> dos testes de integração.
/// </summary>
public partial class Program
{
}
