using FariyadSetu.Api.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FariyadSetu.Api.Data;

/// <summary>
/// Lets "dotnet ef migrations add" and "dotnet ef database update" build a DbContext without
/// starting the whole web application - so creating a migration never runs the seeder or
/// needs the database to be reachable.
///
/// It reads the same infra/.env as the running API, so there is still only one connection string.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .AddRepoDotEnv(Directory.GetCurrentDirectory())
            .AddEnvironmentVariables()
            .Build();

        var connectionString = config.GetConnectionString("Default")
            ?? "Host=localhost;Port=5432;Database=fariyad;Username=fariyad;Password=design-time-only";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AppDbContext(options);
    }
}

file static class ConfigurationBuilderExtensions
{
    /// <summary>Small wrapper so the fluent chain above reads cleanly.</summary>
    public static IConfigurationBuilder AddRepoDotEnv(this IConfigurationBuilder builder, string path)
    {
        DotEnvLoader.AddRepoDotEnv(builder, path);
        return builder;
    }
}
