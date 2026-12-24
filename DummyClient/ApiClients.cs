using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using zombie_survival_3Dgame_Server.Contracts.Auth;
using zombie_survival_3Dgame_Server.Contracts.Gacha;
using zombie_survival_3Dgame_Server.Contracts.Inventory;
using zombie_survival_3Dgame_Server.Contracts.Player;

namespace DummyClient;

internal sealed class ApiFailure(string message) : Exception(message);
internal sealed class InvariantFailure(string message) : Exception(message);
internal sealed record Account(string UserName, string Credential, string UserId, string Token);
internal sealed record ApiResult<T>(int StatusCode, T? Body);

internal sealed class ApiTransport(HttpClient client, RunMetrics metrics)
{
    public async Task<T> SendAsync<T>(string operation, HttpMethod method, string path,
        object? body, string? token, CancellationToken cancellationToken, int expectedStatus = 200)
    {
        var result = await SendResultAsync<T>(operation, method, path, body, token, cancellationToken, [expectedStatus]);
        return result.Body!;
    }

    public async Task<ApiResult<T>> SendResultAsync<T>(string operation, HttpMethod method, string path,
        object? body, string? token, CancellationToken cancellationToken, IReadOnlyCollection<int> expectedStatuses)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var started = Stopwatch.GetTimestamp();
        var status = 0;
        string? error = null;
        metrics.EnterRequest();
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            status = (int)response.StatusCode;
            if (!expectedStatuses.Contains(status))
            {
                error = $"HTTP {status}, expected {string.Join(", ", expectedStatuses)}";
                throw new ApiFailure($"{operation}: {error}");
            }
            if (typeof(T) == typeof(bool)) return new(status, (T)(object)true);
            if (!response.IsSuccessStatusCode) return new(status, default);
            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                        ?? throw new JsonException("응답 JSON이 null입니다.");
            return new(status, value);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            error = "Timeout";
            throw new ApiFailure($"{operation}: Timeout");
        }
        catch (OperationCanceledException)
        {
            error = "Cancelled";
            throw;
        }
        catch (HttpRequestException ex)
        {
            error = $"Transport/{ex.HttpRequestError}";
            throw new ApiFailure($"{operation}: {error}");
        }
        catch (JsonException)
        {
            error = "InvalidJson";
            throw new ApiFailure($"{operation}: InvalidJson");
        }
        finally
        {
            metrics.Record(operation, Stopwatch.GetElapsedTime(started).TotalMilliseconds, status, error);
            metrics.ExitRequest();
        }
    }
}
