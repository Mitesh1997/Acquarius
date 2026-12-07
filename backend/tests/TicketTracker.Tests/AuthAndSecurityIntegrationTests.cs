using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TicketTracker.Api.Controllers;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;

namespace TicketTracker.Tests;

public sealed class AuthAndSecurityIntegrationTests(TestWebApplicationFactory factory)
    : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetTicketsAndUsersAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Register_RequiresAdminRole_ForbidsAnonymousAndAgent()
    {
        using var anonymousClient = factory.CreateClient();
        var anonResp = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            full_name = "Alice Agent",
            email = "alice@test.local",
            password = "Strong#Password123!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        var (agentClient, _) = await factory.RegisterAgentClientAsync("existing@test.local");
        var agentResp = await agentClient.PostAsJsonAsync("/api/auth/register", new
        {
            full_name = "Bob Agent",
            email = "bob@test.local",
            password = "Strong#Password123!"
        });
        Assert.Equal(HttpStatusCode.Forbidden, agentResp.StatusCode);

        using var adminClient = await factory.CreateAdminClientAsync();
        var adminResp = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            full_name = "Carol Agent",
            email = "carol@test.local",
            password = "Strong#Password123!",
            role = AppRoles.Agent
        });
        Assert.Equal(HttpStatusCode.Created, adminResp.StatusCode);
        Assert.Null(ExtractRefreshCookie(adminResp));

        var created = await adminResp.Content.ReadFromJsonAsync<AdminUserDto>(TestWebApplicationFactory.JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("carol@test.local", created.Email);
        Assert.Equal([AppRoles.Agent], created.Roles);
    }

    [Fact]
    public async Task Login_LocksAccountAfterRepeatedFailedAttempts()
    {
        await factory.RegisterAgentClientAsync("lockme@test.local", "Valid#Password123!", "Lock Target");
        using var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            var attempt = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "lockme@test.local",
                password = "Wrong#Password999!"
            });
            if (i < 4)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.Locked, attempt.StatusCode);
            }
        }
    }

    [Fact]
    public async Task RefreshToken_RotatesOnUse_AndRevokesFamilyOnReuseAttack()
    {
        await factory.RegisterAgentClientAsync("rotate@test.local", "Valid#Password123!", "Rotation User");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "rotate@test.local",
            password = "Valid#Password123!"
        });
        loginResp.EnsureSuccessStatusCode();

        var initialCookie = ExtractRefreshCookie(loginResp);
        Assert.False(string.IsNullOrWhiteSpace(initialCookie));

        // 1. Legitimate refresh rotates the cookie
        using var refreshReq1 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refreshReq1.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={initialCookie}");
        var refreshResp1 = await client.SendAsync(refreshReq1);
        Assert.Equal(HttpStatusCode.OK, refreshResp1.StatusCode);

        var rotatedCookie = ExtractRefreshCookie(refreshResp1);
        Assert.False(string.IsNullOrWhiteSpace(rotatedCookie));
        Assert.NotEqual(initialCookie, rotatedCookie);

        // 2. Replay the already-rotated initial cookie -> reuse detected -> 401 and family revoked
        using var replayReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        replayReq.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={initialCookie}");
        var replayResp = await client.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);

        // 3. Previously valid rotated cookie must now also be rejected because family was revoked
        using var followUpReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        followUpReq.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={rotatedCookie}");
        var followUpResp = await client.SendAsync(followUpReq);
        Assert.Equal(HttpStatusCode.Unauthorized, followUpResp.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoints_ForbidAgent_AndAllowAdminToPromoteAndPurge()
    {
        var (agentClient, agentAuth) = await factory.RegisterAgentClientAsync("staff@test.local");
        using var adminClient = await factory.CreateAdminClientAsync();

        var forbiddenUsersResp = await agentClient.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenUsersResp.StatusCode);

        var forbiddenPurgeResp = await agentClient.DeleteAsync("/api/admin/tickets/closed");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPurgeResp.StatusCode);

        var createResp = await agentClient.PostAsJsonAsync("/api/tickets", new
        {
            title = "Closed incident",
            status = "closed",
            priority = "low"
        });
        createResp.EnsureSuccessStatusCode();

        var usersResp = await adminClient.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, usersResp.StatusCode);
        var users = await usersResp.Content.ReadFromJsonAsync<List<AdminUserDto>>(TestWebApplicationFactory.JsonOptions);
        Assert.NotNull(users);
        Assert.Contains(users, u => u.Id == agentAuth.User.Id);

        var promoteResp = await adminClient.PutAsJsonAsync(
            $"/api/admin/users/{agentAuth.User.Id}/role",
            new { role = AppRoles.Admin });
        Assert.Equal(HttpStatusCode.OK, promoteResp.StatusCode);

        var purgeResp = await adminClient.DeleteAsync("/api/admin/tickets/closed");
        Assert.Equal(HttpStatusCode.OK, purgeResp.StatusCode);
        var purgeResult = await purgeResp.Content.ReadFromJsonAsync<PurgeClosedTicketsResultDto>(
            TestWebApplicationFactory.JsonOptions);
        Assert.NotNull(purgeResult);
        Assert.Equal(1, purgeResult.DeletedCount);
    }

    [Fact]
    public async Task TicketAssignment_RequiresAdmin_AndAdminCanCheckStatusByAssignee()
    {
        var (agentClient, agentAuth) = await factory.RegisterAgentClientAsync("assignee@test.local", "Valid#Password123!", "Assigned Agent");
        using var adminClient = await factory.CreateAdminClientAsync();

        // Agent cannot specify assigned_to_user_id on create
        var agentAssignCreate = await agentClient.PostAsJsonAsync("/api/tickets", new
        {
            title = "Should forbid assign",
            assigned_to_user_id = agentAuth.User.Id
        });
        Assert.Equal(HttpStatusCode.Forbidden, agentAssignCreate.StatusCode);

        // Agent creates unassigned ticket
        var createResp = await agentClient.PostAsJsonAsync("/api/tickets", new
        {
            title = "Billing sync issue",
            priority = "high"
        });
        createResp.EnsureSuccessStatusCode();
        var ticket = (await createResp.Content.ReadFromJsonAsync<TicketDto>(TestWebApplicationFactory.JsonOptions))!;

        // Agent cannot call PATCH /assign
        var agentPatchAssign = await agentClient.PatchAsJsonAsync(
            $"/api/tickets/{ticket.Id}/assign",
            new { assigned_to_user_id = agentAuth.User.Id });
        Assert.Equal(HttpStatusCode.Forbidden, agentPatchAssign.StatusCode);

        // Admin assigns ticket to Agent
        var adminAssign = await adminClient.PatchAsJsonAsync(
            $"/api/tickets/{ticket.Id}/assign",
            new { assigned_to_user_id = agentAuth.User.Id });
        Assert.Equal(HttpStatusCode.OK, adminAssign.StatusCode);
        var assigned = await adminAssign.Content.ReadFromJsonAsync<TicketDto>(TestWebApplicationFactory.JsonOptions);
        Assert.NotNull(assigned);
        Assert.Equal(agentAuth.User.Id, assigned.AssignedToUserId);
        Assert.Equal("Assigned Agent", assigned.AssignedToName);

        // Filter tickets by assignee
        var filteredResp = await agentClient.GetAsync($"/api/tickets?assignedToUserId={agentAuth.User.Id}");
        Assert.Equal(HttpStatusCode.OK, filteredResp.StatusCode);
        var filtered = await filteredResp.Content.ReadFromJsonAsync<PagedResult<TicketDto>>(TestWebApplicationFactory.JsonOptions);
        Assert.NotNull(filtered);
        Assert.Single(filtered.Items);

        // Admin checks status-by-assignee breakdown
        var statusResp = await adminClient.GetAsync("/api/admin/tickets/status-by-assignee");
        Assert.Equal(HttpStatusCode.OK, statusResp.StatusCode);
        var summaryRows = await statusResp.Content.ReadFromJsonAsync<List<AssigneeTicketStatusSummaryDto>>(
            TestWebApplicationFactory.JsonOptions);
        Assert.NotNull(summaryRows);
        var agentRow = Assert.Single(summaryRows, r => r.UserId == agentAuth.User.Id);
        Assert.Equal(1, agentRow.Open);
        Assert.Equal(0, agentRow.InProgress);
        Assert.Equal(0, agentRow.Closed);
        Assert.Equal(1, agentRow.Total);
    }

    [Fact]
    public async Task SecurityHeaders_ArePresentOnApiResponses()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task AuthEndpoints_EnforceRateLimiting_With429AndRetryAfter()
    {
        await using var strictFactory = new TestWebApplicationFactory(authPermitLimit: 3);
        await strictFactory.InitializeAsync();
        using var client = strictFactory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            var resp = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "nobody@test.local",
                password = "Wrong#Password123!"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        var limitedResp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "nobody@test.local",
            password = "Wrong#Password123!"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResp.StatusCode);
        Assert.True(limitedResp.Headers.Contains("Retry-After"));
    }

    private static string? ExtractRefreshCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            return null;
        }

        foreach (var header in cookies)
        {
            var prefix = $"{AuthController.RefreshCookieName}=";
            if (header.StartsWith(prefix, StringComparison.Ordinal))
            {
                var valuePart = header[prefix.Length..].Split(';', 2)[0];
                return valuePart;
            }
        }

        return null;
    }
}
