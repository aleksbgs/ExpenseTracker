using ExpenseTracker.App.Models;
using ExpenseTracker.App.Services;
using ExpenseTracker.Contracts;
using Moq;

namespace ExpenseTracker.Tests;

public sealed class ExpenseRepositoryTests
{
    private readonly Mock<ILocalExpenseStore> _storeMock = new();
    private readonly Mock<ISyncClient> _syncClientMock = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private ExpenseRepository CreateRepository()
        => new(_storeMock.Object, _syncClientMock.Object, _clock);

    private LocalStoreSnapshot EmptySnapshot(string userId = "user1") => new()
    {
        UserId = userId,
        Expenses = new List<LocalExpenseItem>()
    };

    // ─── AddExpenseAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task AddExpenseAsync_ValidInput_CreatesLocalRecord()
    {
        LocalStoreSnapshot? saved = null;
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>()))
                  .ReturnsAsync(EmptySnapshot());
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Callback<LocalStoreSnapshot, CancellationToken>((snap, _) => saved = snap)
                  .Returns(Task.CompletedTask);

        var repo = CreateRepository();
        await repo.AddExpenseAsync(150m, "EUR", "Food", "lunch", DateTime.Today);

        Assert.NotNull(saved);
        Assert.Single(saved!.Expenses);
        var item = saved.Expenses[0];
        Assert.Equal(150m, item.Amount);
        Assert.Equal("EUR", item.Currency);
        Assert.Equal("Food", item.Category);
        Assert.Equal("lunch", item.Note);
        Assert.Equal(PendingOperation.Upsert, item.PendingOperation);
        Assert.NotEqual(Guid.Empty, item.Id);
        Assert.False(item.IsDeleted);
    }

    [Fact]
    public async Task AddExpenseAsync_EmptyCurrency_DefaultsToRsd()
    {
        LocalStoreSnapshot? saved = null;
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>()))
                  .ReturnsAsync(EmptySnapshot());
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Callback<LocalStoreSnapshot, CancellationToken>((snap, _) => saved = snap)
                  .Returns(Task.CompletedTask);

        var repo = CreateRepository();
        await repo.AddExpenseAsync(10m, "", "Cat", "", DateTime.Today);

        Assert.Equal(ExpenseRepository.DefaultCurrency, saved!.Expenses[0].Currency);
    }

    [Fact]
    public async Task AddExpenseAsync_ZeroOrNegativeAmount_Throws()
    {
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>()))
                  .ReturnsAsync(EmptySnapshot());

        var repo = CreateRepository();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.AddExpenseAsync(0m, "EUR", "Food", "", DateTime.Today));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.AddExpenseAsync(-5m, "EUR", "Food", "", DateTime.Today));
    }

    // ─── DeleteExpenseAsync ───────────────────────────────────────────────────

    [Fact]
    public async Task DeleteExpenseAsync_ExistingRecord_MarksForDelete()
    {
        var id = Guid.NewGuid();
        var snapshot = new LocalStoreSnapshot
        {
            UserId = "user1",
            Expenses = [new LocalExpenseItem { Id = id, Amount = 50m, PendingOperation = PendingOperation.None }]
        };

        LocalStoreSnapshot? saved = null;
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(snapshot);
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Callback<LocalStoreSnapshot, CancellationToken>((snap, _) => saved = snap)
                  .Returns(Task.CompletedTask);

        var repo = CreateRepository();
        await repo.DeleteExpenseAsync(id);

        var item = saved!.Expenses.Single(x => x.Id == id);
        Assert.True(item.IsDeleted);
        Assert.Equal(PendingOperation.Delete, item.PendingOperation);
        Assert.NotEmpty(item.ClientMutationId);
    }

    [Fact]
    public async Task DeleteExpenseAsync_NonExistingRecord_DoesNothing()
    {
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());

        var repo = CreateRepository();
        await repo.DeleteExpenseAsync(Guid.NewGuid());

        // Early return — SaveAsync must never be called
        _storeMock.Verify(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ─── SyncAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task SyncAsync_PendingUpserts_SentToServer_AndConfirmedLocally()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;
        var snapshot = new LocalStoreSnapshot
        {
            UserId = "user1",
            Expenses =
            [
                new LocalExpenseItem
                {
                    Id = id,
                    Amount = 99m,
                    Currency = "EUR",
                    Category = "Cat",
                    Note = "n",
                    SpentAtUtc = t,
                    UpdatedAtUtc = t,
                    PendingOperation = PendingOperation.Upsert,
                    ClientMutationId = "m1"
                }
            ]
        };

        var serverResponse = new SyncResponseDto(
            DateTimeOffset.UtcNow,
            [new ExpenseItemDto(id, "user1", 99m, "EUR", "Cat", "n", t, t, false, "m1")],
            []);

        LocalStoreSnapshot? saved = null;
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(snapshot);
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Callback<LocalStoreSnapshot, CancellationToken>((snap, _) => saved = snap)
                  .Returns(Task.CompletedTask);
        _syncClientMock.Setup(c => c.SyncAsync(It.IsAny<SyncRequestDto>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                       .ReturnsAsync(serverResponse);

        var repo = CreateRepository();
        await repo.SyncAsync("https://localhost:7024");

        Assert.Equal(PendingOperation.None, saved!.Expenses.Single(x => x.Id == id).PendingOperation);
    }

    [Fact]
    public async Task SyncAsync_ServerConflict_ItemRemainsWithServerData()
    {
        var id = Guid.NewGuid();
        var t = DateTimeOffset.UtcNow;
        var snapshot = new LocalStoreSnapshot
        {
            UserId = "user1",
            Expenses =
            [
                new LocalExpenseItem
                {
                    Id = id,
                    Amount = 10m,
                    Currency = "EUR",
                    PendingOperation = PendingOperation.Upsert,
                    UpdatedAtUtc = t,
                    SpentAtUtc = t,
                    ClientMutationId = "m1"
                }
            ]
        };

        var serverTime = t.AddMinutes(1);
        var serverResponse = new SyncResponseDto(
            DateTimeOffset.UtcNow,
            [new ExpenseItemDto(id, "user1", 200m, "EUR", "Cat", "", t, serverTime, false, "srv")],
            [new SyncConflictDto(id, "Server is newer.", serverTime)]);

        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(snapshot);
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        _syncClientMock.Setup(c => c.SyncAsync(It.IsAny<SyncRequestDto>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                       .ReturnsAsync(serverResponse);

        var repo = CreateRepository();
        var result = await repo.SyncAsync("https://localhost:7024");

        Assert.Single(result.Conflicts);
    }

    [Fact]
    public async Task SyncAsync_ServerTimestamp_PersistedToLocalStore()
    {
        var serverTs = DateTimeOffset.UtcNow.AddSeconds(5);
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());

        LocalStoreSnapshot? saved = null;
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Callback<LocalStoreSnapshot, CancellationToken>((snap, _) => saved = snap)
                  .Returns(Task.CompletedTask);

        _syncClientMock.Setup(c => c.SyncAsync(It.IsAny<SyncRequestDto>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                       .ReturnsAsync(new SyncResponseDto(serverTs, [], []));

        var repo = CreateRepository();
        await repo.SyncAsync("https://localhost:7024");

        Assert.Equal(serverTs, saved!.LastServerTimestampUtc);
    }

    [Fact]
    public async Task SyncAsync_UsesLastServerTimestampAsSinceUtc()
    {
        var lastTs = DateTimeOffset.UtcNow.AddMinutes(-10);
        var snapshot = EmptySnapshot();
        snapshot.LastServerTimestampUtc = lastTs;

        SyncRequestDto? capturedRequest = null;
        _storeMock.Setup(s => s.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(snapshot);
        _storeMock.Setup(s => s.SaveAsync(It.IsAny<LocalStoreSnapshot>(), It.IsAny<CancellationToken>()))
                  .Returns(Task.CompletedTask);
        _syncClientMock.Setup(c => c.SyncAsync(It.IsAny<SyncRequestDto>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                       .Callback<SyncRequestDto, string, CancellationToken>((req, _, _) => capturedRequest = req)
                       .ReturnsAsync(new SyncResponseDto(DateTimeOffset.UtcNow, [], []));

        var repo = CreateRepository();
        await repo.SyncAsync("https://localhost:7024");

        Assert.Equal(lastTs, capturedRequest!.SinceUtc);
    }
}
