using ExpenseTracker.Backend.Services;
using ExpenseTracker.Contracts;
using Grpc.Core;

namespace ExpenseTracker.Backend.Grpc;

public sealed class ExpenseSyncGrpcService(ISyncEngine syncEngine, IConfiguration configuration)
    : ExpenseSync.ExpenseSyncBase
{
    private readonly ISyncEngine _syncEngine = syncEngine;
    private readonly IConfiguration _configuration = configuration;

    public override async Task<ExpenseSyncResponse> Sync(ExpenseSyncRequest request, ServerCallContext context)
    {
        var configuredKey = _configuration["Auth:ApiKey"];
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            var providedKey = context.RequestHeaders.GetValue("x-api-key")?.Trim();
            if (providedKey != configuredKey)
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid or missing API key."));
            }
        }

        var syncRequest = new SyncRequestDto(
            string.IsNullOrWhiteSpace(request.UserId) ? "default-user" : request.UserId,
            ParseNullableDateTime(request.SinceUtc),
            request.Upserts.Select(ToUpsert).ToArray(),
            request.Deletes.Select(ToDelete).ToArray());

        var syncResponse = await _syncEngine.SyncAsync(syncRequest, context.CancellationToken);

        var response = new ExpenseSyncResponse
        {
            ServerTimestampUtc = syncResponse.ServerTimestampUtc.ToString("O")
        };

        response.Changes.AddRange(syncResponse.Changes.Select(change => new ExpenseSnapshotMessage
        {
            Id = change.Id.ToString("D"),
            UserId = change.UserId,
            Amount = (double)change.Amount,
            Currency = change.Currency,
            Category = change.Category,
            Note = change.Note,
            SpentAtUtc = change.SpentAtUtc.ToString("O"),
            UpdatedAtUtc = change.UpdatedAtUtc.ToString("O"),
            IsDeleted = change.IsDeleted,
            ClientMutationId = change.ClientMutationId
        }));

        response.Conflicts.AddRange(syncResponse.Conflicts.Select(conflict => new SyncConflictMessage
        {
            ExpenseId = conflict.ExpenseId.ToString("D"),
            Reason = conflict.Reason,
            CurrentUpdatedAtUtc = conflict.CurrentUpdatedAtUtc.ToString("O")
        }));

        return response;
    }

    private static ExpenseUpsertDto ToUpsert(ExpenseUpsertMessage message)
    {
        return new ExpenseUpsertDto(
            ParseGuid(message.Id),
            (decimal)message.Amount,
            message.Currency,
            message.Category,
            message.Note,
            ParseDateTime(message.SpentAtUtc),
            ParseDateTime(message.UpdatedAtUtc),
            message.ClientMutationId);
    }

    private static ExpenseDeleteDto ToDelete(ExpenseDeleteMessage message)
    {
        return new ExpenseDeleteDto(
            ParseGuid(message.Id),
            ParseDateTime(message.UpdatedAtUtc),
            message.ClientMutationId);
    }

    private static Guid ParseGuid(string value) =>
        Guid.TryParse(value, out var guid) ? guid : Guid.NewGuid();

    private static DateTimeOffset ParseDateTime(string value) =>
        DateTimeOffset.TryParse(value, out var parsed) ? parsed.ToUniversalTime() : DateTimeOffset.UtcNow;

    private static DateTimeOffset? ParseNullableDateTime(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return ParseDateTime(value);
    }
}
