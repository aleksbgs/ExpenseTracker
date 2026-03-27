using ExpenseTracker.App.Models;
using ExpenseTracker.Contracts;

namespace ExpenseTracker.App.Services;

public sealed class ExpenseRepository
{
    private readonly ILocalExpenseStore _localExpenseStore;
    private readonly ISyncClient _syncClient;
    private readonly TimeProvider _timeProvider;

    public ExpenseRepository(
        ILocalExpenseStore localExpenseStore,
        ISyncClient syncClient,
        TimeProvider timeProvider)
    {
        _localExpenseStore = localExpenseStore;
        _syncClient = syncClient;
        _timeProvider = timeProvider;
    }

    public async Task<LocalStoreSnapshot> LoadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        return await _localExpenseStore.LoadAsync(cancellationToken);
    }

    public async Task AddExpenseAsync(
        decimal amount,
        string currency,
        string category,
        string note,
        DateTime localDate,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("Amount must be greater than zero.", nameof(amount));
        }

        var snapshot = await _localExpenseStore.LoadAsync(cancellationToken);
        var spentAt = ConvertLocalDateToUtc(localDate);
        var updatedAt = _timeProvider.GetUtcNow().ToUniversalTime();

        var record = new LocalExpenseItem
        {
            Id = Guid.NewGuid(),
            Amount = amount,
            Currency = NormalizeCurrency(currency),
            Category = NormalizeCategory(category),
            Note = note?.Trim() ?? string.Empty,
            SpentAtUtc = spentAt,
            UpdatedAtUtc = updatedAt,
            IsDeleted = false,
            PendingOperation = PendingOperation.Upsert,
            ClientMutationId = CreateMutationId()
        };

        snapshot.Expenses.Add(record);
        await _localExpenseStore.SaveAsync(snapshot, cancellationToken);
    }

    public async Task DeleteExpenseAsync(Guid expenseId, CancellationToken cancellationToken = default)
    {
        var snapshot = await _localExpenseStore.LoadAsync(cancellationToken);
        var existing = snapshot.Expenses.FirstOrDefault(x => x.Id == expenseId);

        if (existing is null)
        {
            return;
        }

        existing.IsDeleted = true;
        existing.UpdatedAtUtc = _timeProvider.GetUtcNow().ToUniversalTime();
        existing.PendingOperation = PendingOperation.Delete;
        existing.ClientMutationId = CreateMutationId();

        await _localExpenseStore.SaveAsync(snapshot, cancellationToken);
    }

    public async Task<SyncResponseDto> SyncAsync(
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await _localExpenseStore.LoadAsync(cancellationToken);

        var upserts = snapshot.Expenses
            .Where(x => x.PendingOperation == PendingOperation.Upsert)
            .Select(x => new ExpenseUpsertDto(
                x.Id,
                x.Amount,
                x.Currency,
                x.Category,
                x.Note,
                x.SpentAtUtc,
                x.UpdatedAtUtc,
                x.ClientMutationId))
            .ToArray();

        var deletes = snapshot.Expenses
            .Where(x => x.PendingOperation == PendingOperation.Delete)
            .Select(x => new ExpenseDeleteDto(
                x.Id,
                x.UpdatedAtUtc,
                x.ClientMutationId))
            .ToArray();

        var request = new SyncRequestDto(
            snapshot.UserId,
            snapshot.LastServerTimestampUtc,
            upserts,
            deletes);

        var response = await _syncClient.SyncAsync(request, baseUrl, cancellationToken);
        ApplySyncResponse(snapshot, upserts, deletes, response);

        await _localExpenseStore.SaveAsync(snapshot, cancellationToken);
        return response;
    }

    private static void ApplySyncResponse(
        LocalStoreSnapshot snapshot,
        IEnumerable<ExpenseUpsertDto> upserts,
        IEnumerable<ExpenseDeleteDto> deletes,
        SyncResponseDto response)
    {
        var conflictIds = response.Conflicts.Select(x => x.ExpenseId).ToHashSet();
        var mutatedIds = upserts.Select(x => x.Id).Concat(deletes.Select(x => x.Id)).ToHashSet();

        foreach (var change in response.Changes)
        {
            var existing = snapshot.Expenses.FirstOrDefault(x => x.Id == change.Id);
            if (existing is null)
            {
                existing = new LocalExpenseItem
                {
                    Id = change.Id
                };

                snapshot.Expenses.Add(existing);
            }

            existing.Amount = change.Amount;
            existing.Currency = change.Currency;
            existing.Category = change.Category;
            existing.Note = change.Note;
            existing.SpentAtUtc = change.SpentAtUtc;
            existing.UpdatedAtUtc = change.UpdatedAtUtc;
            existing.IsDeleted = change.IsDeleted;
            existing.ClientMutationId = change.ClientMutationId;
            existing.PendingOperation = PendingOperation.None;
        }

        foreach (var expense in snapshot.Expenses.Where(x =>
                     mutatedIds.Contains(x.Id) &&
                     !conflictIds.Contains(x.Id)))
        {
            expense.PendingOperation = PendingOperation.None;
        }

        snapshot.LastServerTimestampUtc = response.ServerTimestampUtc;
    }

    private static DateTimeOffset ConvertLocalDateToUtc(DateTime localDate)
    {
        var localDateTime = localDate.Date.AddHours(12);
        var offset = TimeZoneInfo.Local.GetUtcOffset(localDateTime);
        return new DateTimeOffset(localDateTime, offset).ToUniversalTime();
    }

    public const string DefaultCurrency = "RSD";

    private static string NormalizeCurrency(string currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            return DefaultCurrency;
        }

        return currency.Trim().ToUpperInvariant();
    }

    private static string NormalizeCategory(string category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return "General";
        }

        return category.Trim();
    }

    private static string CreateMutationId() => Guid.NewGuid().ToString("N");
}
