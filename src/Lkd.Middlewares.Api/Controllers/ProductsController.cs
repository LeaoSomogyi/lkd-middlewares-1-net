using Lkd.Middlewares.Api.Dtos;
using Lkd.Middlewares.Api.Pipeline;
using Lkd.Middlewares.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Lkd.Middlewares.Api.Controllers;

/// <summary>
/// CRUD do catálogo. Leitura é pública; escrita exige <c>X-Api-Key</c> (<see cref="RequireApiKeyAttribute"/>).
/// </summary>
/// <remarks>
/// Repare que não há try/catch nem "if null return NotFound()" aqui: o service lança
/// <c>ProductNotFoundException</c> e o <see cref="GlobalExceptionHandler"/> transforma em 404.
/// Validação (400) também não aparece: o <c>[ApiController]</c> faz isso antes da action.
/// </remarks>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(IProductService productService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> GetAll(CancellationToken cancellationToken)
    {
        var products = await productService.GetAllAsync(cancellationToken);
        return Ok(products);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ProductResponse>> GetById(string id, CancellationToken cancellationToken)
    {
        var product = await productService.GetByIdAsync(id, cancellationToken);
        return Ok(product);
    }

    [HttpPost]
    [RequireApiKey]
    // Só documentação: sem isto o OpenAPI anuncia "200" (ele lê a assinatura, não o corpo do método).
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductResponse>> Create(
        [FromBody] ProductRequest request,
        CancellationToken cancellationToken)
    {
        var created = await productService.CreateAsync(request, cancellationToken);

        // 201 + header Location apontando para GET /api/products/{id}.
        // Curiosidade: se a action se chamasse "GetByIdAsync", o MVC removeria o sufixo "Async"
        // do nome da action (SuppressAsyncSuffixInActionNames = true) e nameof(...) não casaria.
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id}")]
    [RequireApiKey]
    public async Task<ActionResult<ProductResponse>> Update(
        string id,
        [FromBody] ProductRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await productService.UpdateAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    [HttpDelete("{id}")]
    [RequireApiKey]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        await productService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
