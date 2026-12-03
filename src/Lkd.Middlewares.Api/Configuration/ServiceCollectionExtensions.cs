using Lkd.Middlewares.Api.Repositories;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Lkd.Middlewares.Api.Configuration;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// MongoDB: <see cref="IMongoClient"/> e <see cref="IMongoDatabase"/> como Singleton
    /// (pool de conexões, thread-safe) e o repository como Scoped.
    /// </summary>
    /// <remarks>
    /// As factories são preguiçosas: o <see cref="MongoClient"/> só é criado quando alguém
    /// resolve o repository. Nos testes o repository é trocado por um fake e o Mongo nunca é tocado.
    /// </remarks>
    public static IServiceCollection AddMongo(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MongoOptions>(configuration.GetSection(MongoOptions.SectionName));

        services.AddSingleton<IMongoClient>(_ =>
        {
            var connectionString = configuration.GetConnectionString(MongoOptions.ConnectionStringName);
            return new MongoClient(string.IsNullOrWhiteSpace(connectionString)
                ? MongoOptions.DefaultConnectionString
                : connectionString);
        });

        services.AddSingleton<IMongoDatabase>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MongoOptions>>().Value;
            return sp.GetRequiredService<IMongoClient>().GetDatabase(options.Database);
        });

        services.AddScoped<IProductRepository, MongoProductRepository>();

        return services;
    }
}
