using Lkd.Middlewares.Api.Configuration;
using Lkd.Middlewares.Api.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Lkd.Middlewares.Tests.Infrastructure;

/// <summary>
/// Sobe a API inteira em memória (TestServer) a partir do <c>Program</c> real,
/// trocando apenas o repository Mongo por um fake.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string ApiKey = "test-api-key";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IProductRepository>();
            services.AddSingleton<IProductRepository, InMemoryProductRepository>();

            // Chave conhecida pelos testes (PostConfigure roda depois de toda a configuração).
            services.PostConfigure<AppOptions>(options => options.ApiKey = ApiKey);
        });
    }
}
