using System.Data.Common;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TicketTracker.Api.Data;
using TicketTracker.Api.DTOs;

namespace TicketTracker.Tests;

public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestAdminEmail = "admin@test.local";
    public const string TestAdminPassword = "Admin#Password123!";
    public const string TestSigningKey = "integration-test-signing-key-minimum-32-chars!!";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) }
    };

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly int _authPermitLimit;

    public TestWebApplicationFactory() : this(authPermitLimit: 100)
    {
    }

    internal TestWebApplicationFactory(int authPermitLimit)
    {
        _authPermitLimit = authPermitLimit;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "TicketTracker.Api",
                ["Jwt:Audience"] = "TicketTracker.Client",
                ["Jwt:SigningKey"] = TestSigningKey,
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jwt:RefreshTokenDays"] = "7",
                ["Security:EnforceHttps"] = "false",
                ["RateLimiting:AuthPermitLimit"] = _authPermitLimit.ToString(),
                ["RateLimiting:WritePermitLimit"] = "200",
                ["SeedAdmin:Email"] = TestAdminEmail,
                ["SeedAdmin:Password"] = TestAdminPassword,
                ["SeedAdmin:FullName"] = "Test Admin"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<TicketDbContext>>();
            services.RemoveAll<DbContextOptions<TicketDbContext>>();
            services.RemoveAll<DbConnection>();

            services.AddDbContext<TicketDbContext>(options =>
                options.UseSqlite(_connection));
        });
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketDbContext>();
        await db.Database.EnsureCreatedAsync();

        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("TestSeeder");
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        await DatabaseSeeder.SeedRolesAndAdminAsync(scope.ServiceProvider, config, logger);
    }

    public new async Task DisposeAsync()
    {
        await _connection.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task ResetTicketsAndUsersAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketDbContext>();
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Tickets;");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM RefreshTokens;");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM AspNetUserRoles;");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM AspNetUsers;");

        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("TestSeeder");
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        await DatabaseSeeder.SeedRolesAndAdminAsync(scope.ServiceProvider, config, logger);
    }

    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = TestAdminEmail, password = TestAdminPassword });
        loginResp.EnsureSuccessStatusCode();
        var auth = (await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    public async Task<(HttpClient Client, AuthResponseDto Auth)> RegisterAgentClientAsync(
        string email = "agent@test.local",
        string password = "Agent#Password123!",
        string fullName = "Test Agent")
    {
        using var adminClient = await CreateAdminClientAsync();
        var registerResp = await adminClient.PostAsJsonAsync(
            "/api/auth/register",
            new { full_name = fullName, email, password, role = "Agent" });
        registerResp.EnsureSuccessStatusCode();

        var agentClient = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await agentClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password });
        loginResp.EnsureSuccessStatusCode();
        var auth = (await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions))!;
        agentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (agentClient, auth);
    }
}
