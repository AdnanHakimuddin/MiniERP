using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using MiniERP.Application.Dtos;
using MiniERP.Infrastructure.Seed;

namespace MiniERP.IntegrationTests;

/// <summary>
/// Boots the real API in-process against a throw-away SQLite file, with the demo data loaded.
/// Settings are passed as environment variables because Program reads configuration at start-up
/// (the same way the app is configured in Docker).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"minierp-it-{Guid.NewGuid():N}.db");

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public ApiFactory()
    {
        Environment.SetEnvironmentVariable("Database__Provider", "Sqlite");
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", $"Data Source={_dbPath}");
        Environment.SetEnvironmentVariable("Jwt__Secret", "integration-test-signing-key-0123456789-abcdefghij");
        Environment.SetEnvironmentVariable("Seed__Enabled", "true");
    }

    public async Task<HttpClient> ClientAsync(string? username = null)
    {
        var client = CreateClient();
        if (username is null) return client;

        var password = username switch
        {
            "admin" => DataSeeder.AdminPassword,
            "accountant" => DataSeeder.AccountantPassword,
            _ => DataSeeder.ViewerPassword
        };
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_dbPath); } catch { /* best effort */ }
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory> { }
