using ExpenseTracker.Contracts;

namespace ExpenseTracker.Backend.Services;

public interface ISyncEngine
{
    Task<SyncResponseDto> SyncAsync(SyncRequestDto request, CancellationToken cancellationToken);
}
