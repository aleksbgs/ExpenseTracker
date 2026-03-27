using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Contracts;
using Microsoft.Maui.Storage;

namespace ExpenseTracker.App.Services;

public sealed class RestSyncClient : ISyncClient
{
    internal const string ApiKeyPreferenceKey = "expense_tracker_api_key";

    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonSerializerOptions = new(JsonSerializerDefaults.Web);

    public RestSyncClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<SyncResponseDto> SyncAsync(
        SyncRequestDto request,
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException("API base URL is required for sync.");
        }

        var normalizedBaseUrl = baseUrl.Trim().TrimEnd('/');
        var endpoint = $"{normalizedBaseUrl}/api/v1/sync";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(request, options: _jsonSerializerOptions)
        };

        var apiKey = Preferences.Get(ApiKeyPreferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            httpRequest.Headers.Add("X-Api-Key", apiKey);
        }

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(
                $"Sync failed ({(int)response.StatusCode}): {payload}");
        }

        var syncResponse = await response.Content.ReadFromJsonAsync<SyncResponseDto>(
            _jsonSerializerOptions,
            cancellationToken);

        return syncResponse ?? new SyncResponseDto(
            DateTimeOffset.UtcNow,
            Array.Empty<ExpenseItemDto>(),
            Array.Empty<SyncConflictDto>());
    }
}
