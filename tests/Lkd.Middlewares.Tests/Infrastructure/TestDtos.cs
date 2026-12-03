namespace Lkd.Middlewares.Tests.Infrastructure;

// DTOs do lado do "cliente" — propositalmente independentes dos DTOs da API,
// para que os testes validem o CONTRATO JSON e não a classe C#.

public sealed record ProductDto(string Id, string Name, string Sku, decimal Price, int Stock, DateTime CreatedAt);

public sealed record TraceDto(string CorrelationId, string Stack, string[] Steps);

public sealed record HealthDto(string Status);
