using Microsoft.EntityFrameworkCore;
using MiniERP.Application.Abstractions;
using MiniERP.Infrastructure.Persistence;
using MiniERP.Infrastructure.Seed;

namespace MiniERP.Api.Infrastructure;

public static class DatabaseInitializer
{
    /// <summary>Creates the schema (retrying while SQL Server starts up) and optionally loads the demo data.</summary>
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        var db = services.GetRequiredService<ErpDbContext>();

        const int maxAttempts = 15;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.EnsureCreatedAsync();
                break;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning("Database not ready (attempt {Attempt}/{Max}): {Message}", attempt, maxAttempts, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }

        if (configuration.GetValue<bool>("Seed:Enabled"))
        {
            await DataSeeder.SeedAsync(db, services.GetRequiredService<IPasswordHasher>(),
                services.GetRequiredService<IDateTimeProvider>().Today);
            logger.LogInformation("Demo data is available.");
        }
    }
}
