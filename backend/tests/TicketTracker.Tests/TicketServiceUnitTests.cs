using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TicketTracker.Api.Data;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;
using TicketTracker.Api.Services;

namespace TicketTracker.Tests;

public sealed class TicketServiceUnitTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero));
    private TicketDbContext _db = null!;
    private TicketService _service = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TicketDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new TicketDbContext(options);
        await _db.Database.EnsureCreatedAsync();
        _service = new TicketService(_db, _clock);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task CreateAndUpdate_ManageTimestampsAndWhitespaceDeterministically()
    {
        var createResult = await _service.CreateAsync(new CreateTicketRequest
        {
            Title = "  API rate limit  ",
            Description = "   "
        });
        Assert.True(createResult.AssigneeValid);
        var created = createResult.Ticket!;

        Assert.Equal("API rate limit", created.Title);
        Assert.Null(created.Description);
        Assert.Equal(TicketStatus.Open, created.Status);
        Assert.Equal(TicketPriority.Medium, created.Priority);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, created.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, created.UpdatedAt);

        _clock.Advance(TimeSpan.FromMinutes(15));

        var updated = await _service.UpdateStatusAsync(created.Id, TicketStatus.Closed);
        Assert.NotNull(updated);
        Assert.Equal(TicketStatus.Closed, updated.Status);
        Assert.Equal(created.CreatedAt, updated.CreatedAt);
        Assert.Equal(created.CreatedAt.AddMinutes(15), updated.UpdatedAt);
    }

    [Fact]
    public async Task GetSummaryAsync_WhenEmpty_ReturnsZeroCountsForAllCategories()
    {
        var summary = await _service.GetSummaryAsync();

        Assert.Equal(0, summary.Total);
        Assert.Equal(0, summary.ByStatus.Open);
        Assert.Equal(0, summary.ByStatus.InProgress);
        Assert.Equal(0, summary.ByStatus.Closed);
        Assert.Equal(0, summary.ByPriority.Low);
        Assert.Equal(0, summary.ByPriority.Medium);
        Assert.Equal(0, summary.ByPriority.High);
    }

    private sealed class FakeTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
