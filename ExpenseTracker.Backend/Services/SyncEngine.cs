using ExpenseTracker.Backend.Data;
using ExpenseTracker.Backend.Domain;
using ExpenseTracker.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Backend.Services;

public sealed class SyncEngine(ExpenseDbContext dbContext, TimeProvider timeProvider) : ISyncEngine
{
    private const string TombstoneCurrency = "XXX";
    private const string TombstoneCategory = "_deleted";

    private readonly ExpenseDbContext _dbContext = dbContext;
    private readonly TimeProvider _timeProvider = timeProvider;

    public async Task<SyncResponseDto> SyncAsync(SyncRequestDto request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserId))
        {
            throw new ArgumentException("UserId is required.", nameof(request));
        }

        var normalizedUserId = request.UserId.Trim();
        var conflicts = new List<SyncConflictDto>();

        var touchedIds = request.Upserts
            .Select(x => x.Id)
            .Concat(request.Deletes.Select(x => x.Id))
            .Distinct()
            .ToArray();

        var existingById = new Dictionary<Guid, ExpenseRecord>();

        if (touchedIds.Length > 0)
        {
            var existingRecords = await _dbContext.Expenses
                .Where(x => x.UserId == normalizedUserId && touchedIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

            foreach (var record in existingRecords)
            {
                existingById[record.Id] = record;
            }
        }

        foreach (var upsert in request.Upserts)
        {
            var incomingUpdatedAt = NormalizeUtc(upsert.UpdatedAtUtc);

            if (!existingById.TryGetValue(upsert.Id, out var existing))
            {
                existing = new ExpenseRecord
                {
                    UserId = normalizedUserId,
                    Id = upsert.Id
                };

                existingById[upsert.Id] = existing;
                _dbContext.Expenses.Add(existing);
            }
            else if (existing.UpdatedAtUtc > incomingUpdatedAt)
            {
                conflicts.Add(new SyncConflictDto(
                    upsert.Id,
                    "Server record is newer than incoming upsert.",
                    existing.UpdatedAtUtc));

                continue;
            }

            existing.Amount = upsert.Amount;
            existing.Currency = NormalizeCurrency(upsert.Currency);
            existing.Category = NormalizeCategory(upsert.Category);
            existing.Note = upsert.Note?.Trim() ?? string.Empty;
            existing.SpentAtUtc = NormalizeUtc(upsert.SpentAtUtc);
            existing.UpdatedAtUtc = incomingUpdatedAt;
            existing.IsDeleted = false;
            existing.ClientMutationId = NormalizeMutationId(upsert.ClientMutationId);
        }

        foreach (var deletion in request.Deletes)
        {
            var incomingUpdatedAt = NormalizeUtc(deletion.UpdatedAtUtc);

            if (!existingById.TryGetValue(deletion.Id, out var existing))
            {
                existing = new ExpenseRecord
                {
                    UserId = normalizedUserId,
                    Id = deletion.Id,
                    Amount = 0,
                    Currency = TombstoneCurrency,
                    Category = TombstoneCategory,
                    Note = string.Empty,
                    SpentAtUtc = incomingUpdatedAt,
                    UpdatedAtUtc = incomingUpdatedAt,
                    IsDeleted = true,
                    ClientMutationId = NormalizeMutationId(deletion.ClientMutationId)
                };

                existingById[deletion.Id] = existing;
                _dbContext.Expenses.Add(existing);
                continue;
            }

            if (existing.UpdatedAtUtc > incomingUpdatedAt)
            {
                conflicts.Add(new SyncConflictDto(
                    deletion.Id,
                    "Server record is newer than incoming delete.",
                    existing.UpdatedAtUtc));

                continue;
            }

            existing.IsDeleted = true;
            existing.UpdatedAtUtc = incomingUpdatedAt;
            existing.ClientMutationId = NormalizeMutationId(deletion.ClientMutationId);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var changes = await _dbContext.Expenses
            .AsNoTracking()
            .Where(x => x.UserId == normalizedUserId)
            .ToListAsync(cancellationToken);

        if (request.SinceUtc is DateTimeOffset sinceUtc)
        {
            var normalizedSince = NormalizeUtc(sinceUtc);
            changes = changes
                .Where(x => x.UpdatedAtUtc > normalizedSince)
                .ToList();
        }

        changes = changes
            .OrderBy(x => x.UpdatedAtUtc)
            .ThenBy(x => x.Id)
            .ToList();

        var serverTimestamp = NormalizeUtc(_timeProvider.GetUtcNow());

        return new SyncResponseDto(
            serverTimestamp,
            changes.Select(ToContract).ToArray(),
            conflicts.OrderBy(x => x.CurrentUpdatedAtUtc).ToArray());
    }

    public static ExpenseItemDto ToContract(ExpenseRecord source) =>
        new(
            source.Id,
            source.UserId,
            source.Amount,
            source.Currency,
            source.Category,
            source.Note,
            source.SpentAtUtc,
            source.UpdatedAtUtc,
            source.IsDeleted,
            source.ClientMutationId);

    private static DateTimeOffset NormalizeUtc(DateTimeOffset value) => value.ToUniversalTime();

    private static string NormalizeCurrency(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return TombstoneCurrency;
        }

        return value.Trim().ToUpperInvariant();
    }

    private static string NormalizeCategory(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "General";
        }

        return value.Trim();
    }

    private static string NormalizeMutationId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Guid.NewGuid().ToString("N");
        }

        return value.Trim();
    }
}
