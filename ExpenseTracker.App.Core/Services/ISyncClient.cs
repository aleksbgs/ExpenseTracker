using ExpenseTracker.Contracts;

namespace ExpenseTracker.App.Services;

public interface ISyncClient
{
    Task<SyncResponseDto> SyncAsync(SyncRequestDto request, string baseUrl, CancellationToken cancellationToken = default);
}
