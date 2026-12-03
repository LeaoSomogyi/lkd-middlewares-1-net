using Lkd.Middlewares.Api.Domain;
using Lkd.Middlewares.Api.Dtos;
using Lkd.Middlewares.Api.Repositories;

namespace Lkd.Middlewares.Api.Services;

public sealed class ProductService(IProductRepository repository, TimeProvider timeProvider) : IProductService
{
    public async Task<IReadOnlyList<ProductResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var products = await repository.GetAllAsync(cancellationToken);
        return products.Select(p => p.ToResponse()).ToList();
    }

    public async Task<ProductResponse> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken)
            ?? throw new ProductNotFoundException(id);

        return product.ToResponse();
    }

    public async Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = new Product { CreatedAt = UtcNowMillis() };
        request.ApplyTo(product);

        var created = await repository.AddAsync(product, cancellationToken);
        return created.ToResponse();
    }

    public async Task<ProductResponse> UpdateAsync(string id, ProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken)
            ?? throw new ProductNotFoundException(id);

        // PUT = substituição dos campos editáveis; createdAt é preservado.
        request.ApplyTo(product);

        if (!await repository.UpdateAsync(product, cancellationToken))
        {
            throw new ProductNotFoundException(id);
        }

        return product.ToResponse();
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!await repository.DeleteAsync(id, cancellationToken))
        {
            throw new ProductNotFoundException(id);
        }
    }

    /// <summary>
    /// O BSON date do Mongo guarda MILISSEGUNDOS. Truncamos aqui para que a resposta do POST
    /// seja idêntica à de um GET posterior (sem os 7 dígitos de ticks do .NET).
    /// </summary>
    private DateTime UtcNowMillis()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
