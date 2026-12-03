namespace Lkd.Middlewares.Api.Dtos;

/// <summary>
/// Representação pública do produto. Serializado em camelCase (padrão do ASP.NET Core):
/// <c>{ "id", "name", "sku", "price", "stock", "createdAt" }</c>.
/// </summary>
public sealed record ProductResponse(
    string Id,
    string Name,
    string Sku,
    decimal Price,
    int Stock,
    DateTime CreatedAt);
