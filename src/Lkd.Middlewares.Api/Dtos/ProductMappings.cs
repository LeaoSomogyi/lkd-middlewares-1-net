using Lkd.Middlewares.Api.Domain;

namespace Lkd.Middlewares.Api.Dtos;

/// <summary>
/// Mapeamento manual entidade ⇄ DTO. Simples de propósito: mapeadores (AutoMapper, Mapster,
/// MapStruct...) são tema de outro post da série.
/// </summary>
public static class ProductMappings
{
    public static ProductResponse ToResponse(this Product product) => new(
        product.Id ?? string.Empty,
        product.Name,
        product.Sku,
        product.Price,
        product.Stock,
        product.CreatedAt);

    /// <summary>Copia os campos editáveis do request para a entidade (usado no POST e no PUT).</summary>
    public static void ApplyTo(this ProductRequest request, Product product)
    {
        product.Name = (request.Name ?? string.Empty).Trim();
        product.Sku = (request.Sku ?? string.Empty).Trim();
        product.Price = request.Price.GetValueOrDefault();
        product.Stock = request.Stock.GetValueOrDefault();
    }
}
