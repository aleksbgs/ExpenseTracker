using ExpenseTracker.App.Services;
using ExpenseTracker.Backend.Grpc;
using ExpenseTracker.Contracts;
using Grpc.Net.Client;
using Grpc.Net.Client.Web;
using Microsoft.Maui.Storage;

namespace ExpenseTracker.App.Services;

/// <summary>
/// gRPC-Web sync client. Uses <see cref="GrpcWebHandler"/> so it works on all
/// MAUI platforms (iOS, Android, macOS, Windows) without HTTP/2 being required.
/// </summary>
public sealed class GrpcSyncClient : ISyncClient
{
    internal const string ApiKeyMetadataKey = "x-api-key";

    public async Task<SyncResponseDto> SyncAsync(
        SyncRequestDto request,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException("API base URL is required for gRPC sync.");
        }

        var normalizedBaseUrl = baseUrl.Trim().TrimEnd('/');

        var grpcWebHandler = new GrpcWebHandler(GrpcWebMode.GrpcWeb, new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        });

        using var channel = GrpcChannel.ForAddress(normalizedBaseUrl,
            new GrpcChannelOptions { HttpHandler = grpcWebHandler });

        var client = new ExpenseSync.ExpenseSyncClient(channel);

        var grpcRequest = BuildGrpcRequest(request);
        var headers = BuildHeaders();

        var grpcResponse = await client.SyncAsync(grpcRequest, headers, cancellationToken: cancellationToken);

        return ConvertResponse(grpcResponse);
    }

    private static ExpenseSyncRequest BuildGrpcRequest(SyncRequestDto request)
    {
        var grpcRequest = new ExpenseSyncRequest
        {
            UserId = request.UserId,
            SinceUtc = request.SinceUtc?.ToString("O") ?? string.Empty
        };

        foreach (var upsert in request.Upserts)
        {
            grpcRequest.Upserts.Add(new ExpenseUpsertMessage
            {
                Id = upsert.Id.ToString("D"),
                Amount = (double)upsert.Amount,
                Currency = upsert.Currency,
                Category = upsert.Category,
                Note = upsert.Note,
                SpentAtUtc = upsert.SpentAtUtc.ToString("O"),
                UpdatedAtUtc = upsert.UpdatedAtUtc.ToString("O"),
                ClientMutationId = upsert.ClientMutationId
            });
        }

        foreach (var delete in request.Deletes)
        {
            grpcRequest.Deletes.Add(new ExpenseDeleteMessage
            {
                Id = delete.Id.ToString("D"),
                UpdatedAtUtc = delete.UpdatedAtUtc.ToString("O"),
                ClientMutationId = delete.ClientMutationId
            });
        }

        return grpcRequest;
    }

    private static Grpc.Core.Metadata BuildHeaders()
    {
        var headers = new Grpc.Core.Metadata();
        var apiKey = Preferences.Get(RestSyncClient.ApiKeyPreferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            headers.Add(ApiKeyMetadataKey, apiKey);
        }

        return headers;
    }

    private static SyncResponseDto ConvertResponse(ExpenseSyncResponse grpcResponse)
    {
        var serverTimestamp = DateTimeOffset.TryParse(grpcResponse.ServerTimestampUtc, out var ts)
            ? ts
            : DateTimeOffset.UtcNow;

        var changes = grpcResponse.Changes
            .Select(c => new ExpenseItemDto(
                Guid.TryParse(c.Id, out var id) ? id : Guid.Empty,
                c.UserId,
                (decimal)c.Amount,
                c.Currency,
                c.Category,
                c.Note,
                DateTimeOffset.TryParse(c.SpentAtUtc, out var spentAt) ? spentAt : DateTimeOffset.MinValue,
                DateTimeOffset.TryParse(c.UpdatedAtUtc, out var updatedAt) ? updatedAt : DateTimeOffset.MinValue,
                c.IsDeleted,
                c.ClientMutationId))
            .ToArray();

        var conflicts = grpcResponse.Conflicts
            .Select(c => new SyncConflictDto(
                Guid.TryParse(c.ExpenseId, out var eid) ? eid : Guid.Empty,
                c.Reason,
                DateTimeOffset.TryParse(c.CurrentUpdatedAtUtc, out var cat) ? cat : DateTimeOffset.MinValue))
            .ToArray();

        return new SyncResponseDto(serverTimestamp, changes, conflicts);
    }
}
