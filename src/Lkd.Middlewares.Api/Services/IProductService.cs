using Lkd.Middlewares.Api.Dtos;

namespace Lkd.Middlewares.Api.Services;

/// <summary>
/// Regras de negócio do catálogo. Quando o produto não existe, lança
/// <see cref="Domain.ProductNotFoundException"/> (vira 404 no <c>GlobalExceptionHandler</c>).
/// </summary>
public interface IProductService
{
    Task<IReadOnlyList<ProductResponse>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<ProductResponse> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default);

    Task<ProductResponse> UpdateAsync(string id, ProductRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}
