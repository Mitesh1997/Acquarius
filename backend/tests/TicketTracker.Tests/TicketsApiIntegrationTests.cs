using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;

namespace TicketTracker.Tests;

public sealed class TicketsApiIntegrationTests(TestWebApplicationFactory factory)
    : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) }
    };

    private readonly HttpClient _client = factory.CreateClient();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CreateTicket_WithValidPayload_ReturnsCreatedAndPersistsDefaults()
    {
        var payload = new
        {
            title = "  Payment webhook timeout  ",
            description = "  Stripe webhooks return 504 intermittently  ",
            priority = "high"
        };

        var response = await _client.PostAsJsonAsync("/api/tickets", payload);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var created = await response.Content.ReadFromJsonAsync<TicketDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.True(created.Id > 0);
        Assert.Equal("Payment webhook timeout", created.Title);
        Assert.Equal("Stripe webhooks return 504 intermittently", created.Description);
        Assert.Equal(TicketStatus.Open, created.Status);
        Assert.Equal(TicketPriority.High, created.Priority);
        Assert.Equal(created.CreatedAt, created.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateTicket_WithBlankTitle_Returns400ValidationProblemDetails(string title)
    {
        var response = await _client.PostAsJsonAsync("/api/tickets", new { title });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.NotEmpty(problem.Errors);
    }

    [Fact]
    public async Task CreateTicket_WithTitleOver120Characters_Returns400ValidationProblemDetails()
    {
        var tooLongTitle = new string('A', 121);
        var response = await _client.PostAsJsonAsync("/api/tickets", new { title = tooLongTitle });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.True(problem.Errors.ContainsKey("Title"));
    }

    [Fact]
    public async Task CreateTicket_WithInvalidEnumValue_Returns400BadRequest()
    {
        using var content = new StringContent(
            """{"title":"Valid title","priority":"urgent"}""",
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/tickets", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetById_WhenMissing_Returns404ProblemDetails()
    {
        var response = await _client.GetAsync("/api/tickets/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Ticket not found.", problem.Title);
    }

    [Fact]
    public async Task GetTickets_FiltersByStatusAndSearchesTitleCaseInsensitively()
    {
        await SeedTicketAsync("Login button broken", "Cannot submit form", "open", "high");
        await SeedTicketAsync("LOGIN redirect loop", "After OAuth callback", "in_progress", "medium");
        await SeedTicketAsync("Invoice PDF typo", "Header misaligned", "in_progress", "low");

        var response = await _client.GetAsync("/api/tickets?status=in_progress&search=login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<TicketDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Single(page.Items);
        Assert.Equal("LOGIN redirect loop", page.Items[0].Title);
        Assert.Equal(TicketStatus.InProgress, page.Items[0].Status);
    }

    [Fact]
    public async Task GetTickets_EscapesLikeWildcardsInTitleSearch()
    {
        await SeedTicketAsync("100% CPU spike on worker", null, "open", "high");
        await SeedTicketAsync("1000 requests queued", null, "open", "low");

        var response = await _client.GetAsync("/api/tickets?search=%25");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<TicketDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("100% CPU spike on worker", page.Items[0].Title);
    }

    [Fact]
    public async Task GetTickets_PaginatesResults()
    {
        for (var i = 1; i <= 5; i++)
        {
            await SeedTicketAsync($"Ticket {i}", null, "open", "medium");
        }

        var response = await _client.GetAsync("/api/tickets?page=2&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PagedResult<TicketDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result.Page);
        Assert.Equal(2, result.PageSize);
        Assert.Equal(5, result.TotalCount);
        Assert.Equal(3, result.TotalPages);
        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public async Task UpdateAndPatchStatus_ModifyTicketAndRefreshUpdatedAt()
    {
        var created = await SeedTicketAsync("Initial title", "Initial desc", "open", "low");

        var patchResp = await _client.PatchAsJsonAsync(
            $"/api/tickets/{created.Id}/status",
            new { status = "in_progress" });
        Assert.Equal(HttpStatusCode.OK, patchResp.StatusCode);
        var patched = await patchResp.Content.ReadFromJsonAsync<TicketDto>(JsonOptions);
        Assert.NotNull(patched);
        Assert.Equal(TicketStatus.InProgress, patched.Status);
        Assert.Equal("Initial title", patched.Title);

        var putResp = await _client.PutAsJsonAsync(
            $"/api/tickets/{created.Id}",
            new
            {
                title = "Updated title",
                description = "Updated desc",
                status = "closed",
                priority = "high"
            });
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
        var updated = await putResp.Content.ReadFromJsonAsync<TicketDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal("Updated title", updated.Title);
        Assert.Equal("Updated desc", updated.Description);
        Assert.Equal(TicketStatus.Closed, updated.Status);
        Assert.Equal(TicketPriority.High, updated.Priority);
        Assert.True(updated.UpdatedAt >= created.CreatedAt);
    }

    [Fact]
    public async Task DeleteTicket_RemovesEntityAndReturnsNoContent()
    {
        var created = await SeedTicketAsync("Temporary ticket", null, "open", "low");

        var deleteResp = await _client.DeleteAsync($"/api/tickets/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        var getResp = await _client.GetAsync($"/api/tickets/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResp.StatusCode);
    }

    [Fact]
    public async Task GetSummary_ReturnsCountsPerStatusAndPriority()
    {
        await SeedTicketAsync("T1", null, "open", "high");
        await SeedTicketAsync("T2", null, "open", "medium");
        await SeedTicketAsync("T3", null, "in_progress", "high");
        await SeedTicketAsync("T4", null, "closed", "low");

        var response = await _client.GetAsync("/api/tickets/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<TicketSummaryDto>(JsonOptions);
        Assert.NotNull(summary);
        Assert.Equal(4, summary.Total);
        Assert.Equal(2, summary.ByStatus.Open);
        Assert.Equal(1, summary.ByStatus.InProgress);
        Assert.Equal(1, summary.ByStatus.Closed);
        Assert.Equal(1, summary.ByPriority.Low);
        Assert.Equal(1, summary.ByPriority.Medium);
        Assert.Equal(2, summary.ByPriority.High);
    }

    [Fact]
    public async Task GetTickets_WithInvalidStatusQueryParam_Returns400ValidationProblemDetails()
    {
        var response = await _client.GetAsync("/api/tickets?status=unknown_state");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
    }

    [Fact]
    public async Task SwaggerAndHealthEndpoints_RespondSuccessfully()
    {
        var healthResponse = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

        var swaggerResponse = await _client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, swaggerResponse.StatusCode);
        var swaggerJson = await swaggerResponse.Content.ReadAsStringAsync();
        Assert.Contains("/api/tickets", swaggerJson);
        Assert.Contains("/api/tickets/summary", swaggerJson);
    }

    private async Task<TicketDto> SeedTicketAsync(
        string title,
        string? description,
        string status,
        string priority)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/tickets",
            new { title, description, status, priority });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TicketDto>(JsonOptions))!;
    }
}
