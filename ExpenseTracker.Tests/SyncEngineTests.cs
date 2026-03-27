using ExpenseTracker.Backend.Data;
using ExpenseTracker.Backend.Services;
using ExpenseTracker.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Tests;

public sealed class SyncEngineTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ExpenseDbContext _dbContext;
    private readonly FakeTimeProvider _clock;
    private readonly SyncEngine _engine;

    public SyncEngineTests()
    {
        // Keep the connection open so the in-memory DB lives for the entire test.
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<ExpenseDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new ExpenseDbContext(options);
        _dbContext.Database.EnsureCreated();

        _clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        _engine = new SyncEngine(_dbContext, _clock);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
    }

    // ─── Upsert ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task SyncAsync_NewUpsert_CreatesRecord()
    {
        var id = Guid.NewGuid();
        var request = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 100m, "EUR", "Food", "lunch",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "mut-1")
        ]);

        var response = await _engine.SyncAsync(request, CancellationToken.None);

        Assert.Empty(response.Conflicts);
        Assert.Single(response.Changes, c => c.Id == id && c.Amount == 100m && c.Currency == "EUR");
    }

    [Fact]
    public async Task SyncAsync_UpsertNewerThanServer_UpdatesRecord()
    {
        var id = Guid.NewGuid();
        var t1 = DateTimeOffset.UtcNow.AddMinutes(-5);
        var t2 = DateTimeOffset.UtcNow;

        var initial = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 50m, "RSD", "Cat", "note", t1, t1, "mut-1")
        ]);
        await _engine.SyncAsync(initial, CancellationToken.None);

        var update = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 75m, "RSD", "Cat", "updated", t1, t2, "mut-2")
        ]);
        var response = await _engine.SyncAsync(update, CancellationToken.None);

        Assert.Empty(response.Conflicts);
        Assert.Single(response.Changes, c => c.Id == id && c.Amount == 75m && c.Note == "updated");
    }

    [Fact]
    public async Task SyncAsync_UpsertOlderThanServer_ReturnsConflict()
    {
        var id = Guid.NewGuid();
        var tServer = DateTimeOffset.UtcNow;
        var tClient = tServer.AddMinutes(-1);

        var initial = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 100m, "EUR", "Food", "", tServer, tServer, "mut-1")
        ]);
        await _engine.SyncAsync(initial, CancellationToken.None);

        var stale = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 200m, "EUR", "Food", "stale", tClient, tClient, "mut-2")
        ]);
        var response = await _engine.SyncAsync(stale, CancellationToken.None);

        Assert.Single(response.Conflicts, c => c.ExpenseId == id);
    }

    // ─── Delete ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task SyncAsync_DeleteExistingRecord_MarksItDeleted()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;

        await _engine.SyncAsync(BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 50m, "RSD", "Cat", "", t, t, "mut-1")
        ]), CancellationToken.None);

        var tDelete = t.AddSeconds(1);
        var response = await _engine.SyncAsync(BuildRequest("user1", deletes:
        [
            new ExpenseDeleteDto(id, tDelete, "mut-2")
        ]), CancellationToken.None);

        Assert.Empty(response.Conflicts);
        Assert.Single(response.Changes, c => c.Id == id && c.IsDeleted);
    }

    [Fact]
    public async Task SyncAsync_DeleteNonExistingRecord_CreatesTombstone()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;

        var response = await _engine.SyncAsync(BuildRequest("user1", deletes:
        [
            new ExpenseDeleteDto(id, t, "mut-tombstone")
        ]), CancellationToken.None);

        Assert.Empty(response.Conflicts);
        Assert.Single(response.Changes, c => c.Id == id && c.IsDeleted);
    }

    [Fact]
    public async Task SyncAsync_DeleteOlderThanServer_ReturnsConflict()
    {
        var id = Guid.NewGuid();
        var tServer = DateTimeOffset.UtcNow;
        var tClient = tServer.AddMinutes(-1);

        await _engine.SyncAsync(BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 50m, "RSD", "Cat", "", tServer, tServer, "mut-1")
        ]), CancellationToken.None);

        var response = await _engine.SyncAsync(BuildRequest("user1", deletes:
        [
            new ExpenseDeleteDto(id, tClient, "mut-stale-delete")
        ]), CancellationToken.None);

        Assert.Single(response.Conflicts, c => c.ExpenseId == id);
    }

    // ─── SinceUtc ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task SyncAsync_WithSinceUtc_FiltersOlderChanges()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var tOld = DateTimeOffset.UtcNow.AddHours(-2);
        var tNew = DateTimeOffset.UtcNow;

        await _engine.SyncAsync(BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id1, 10m, "RSD", "A", "", tOld, tOld, "m1"),
            new ExpenseUpsertDto(id2, 20m, "EUR", "B", "", tNew, tNew, "m2")
        ]), CancellationToken.None);

        var sinceCutoff = tOld.AddMinutes(1);
        var response = await _engine.SyncAsync(
            BuildRequest("user1", sinceUtc: sinceCutoff), CancellationToken.None);

        Assert.DoesNotContain(response.Changes, c => c.Id == id1);
        Assert.Contains(response.Changes, c => c.Id == id2);
    }

    [Fact]
    public async Task SyncAsync_WithoutSinceUtc_ReturnsAllChanges()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var t = DateTimeOffset.UtcNow;

        await _engine.SyncAsync(BuildRequest("user1", upserts: ids
            .Select((id, i) => new ExpenseUpsertDto(id, i * 10m, "RSD", "Cat", "", t, t, $"m{i}"))
            .ToArray()), CancellationToken.None);

        var response = await _engine.SyncAsync(BuildRequest("user1"), CancellationToken.None);

        Assert.Equal(3, response.Changes.Count);
    }

    // ─── UserId isolation ─────────────────────────────────────────────────────

    [Fact]
    public async Task SyncAsync_DifferentUsers_DataIsolated()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;

        await _engine.SyncAsync(BuildRequest("user-A", upserts:
        [
            new ExpenseUpsertDto(id, 99m, "EUR", "Cat", "", t, t, "m1")
        ]), CancellationToken.None);

        var responseB = await _engine.SyncAsync(BuildRequest("user-B"), CancellationToken.None);

        Assert.Empty(responseB.Changes);
    }

    [Fact]
    public async Task SyncAsync_EmptyUserId_Throws()
    {
        var request = new SyncRequestDto("  ", null, [], []);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _engine.SyncAsync(request, CancellationToken.None));
    }

    // ─── Currency & category normalization ────────────────────────────────────

    [Fact]
    public async Task SyncAsync_NormalizesCurrencyToUpperCase()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;
        var request = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 10m, "eur", "Cat", "", t, t, "m1")
        ]);

        var response = await _engine.SyncAsync(request, CancellationToken.None);

        Assert.Single(response.Changes, c => c.Currency == "EUR");
    }

    [Fact]
    public async Task SyncAsync_EmptyCurrency_FallsBackToXxx()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;
        var request = BuildRequest("user1", upserts:
        [
            new ExpenseUpsertDto(id, 10m, "", "Cat", "", t, t, "m1")
        ]);

        var response = await _engine.SyncAsync(request, CancellationToken.None);

        Assert.Single(response.Changes, c => c.Currency == "XXX");
    }

    // ─── Server timestamp ─────────────────────────────────────────────────────

    [Fact]
    public async Task SyncAsync_ReturnsCurrentServerTimestamp()
    {
        var expected = _clock.GetUtcNow();
        var response = await _engine.SyncAsync(BuildRequest("user1"), CancellationToken.None);

        Assert.Equal(expected.ToUniversalTime(), response.ServerTimestampUtc.ToUniversalTime());
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static SyncRequestDto BuildRequest(
        string userId,
        DateTimeOffset? sinceUtc = null,
        ExpenseUpsertDto[]? upserts = null,
        ExpenseDeleteDto[]? deletes = null)
        => new(userId, sinceUtc, upserts ?? [], deletes ?? []);
}

/// <summary>
/// Minimal <see cref="TimeProvider"/> with a fixed clock for deterministic tests.
/// </summary>
internal sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    private readonly DateTimeOffset _utcNow = utcNow;
    public override DateTimeOffset GetUtcNow() => _utcNow;
}
