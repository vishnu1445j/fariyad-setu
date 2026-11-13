using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FariyadSetu.Api.Services;

// ---------------------------------------------------------------- what the AI service returns
// Field names follow the Python service (snake_case); the serializer options below map them.

public record AiVillageCandidate(string Code, string NameGu, string NameEn, double Score, bool Accepted);

public record AiSuggestion(string SubCategory, string Category, string NameGu, string NameEn, double Confidence);

public record AiSafety(string Code, string ReasonGu, string ReasonEn, string Evidence);

public record AiEntities(int? DaysWithoutService, List<string>? Landmarks, List<string>? PersonalDataRemoved);

public record AiAnalyzeResponse(
    string? Category,
    string? SubCategory,
    string? Priority,
    double Confidence,
    bool AutoRoute,
    List<AiVillageCandidate> VillageCandidates,
    AiEntities Entities,
    string SummaryGu,
    string SummaryEn,
    string TextGu,
    string Script,
    string Engine,
    string ModelVersion,
    AiSafety? SafetyOverride,
    List<AiSuggestion> Suggestions,
    string? FallbackReason,
    int ProcessingMs);

public record AiTranscript(string TextGu, double Confidence, string Engine, bool IsDemo, List<string> EnginesTried);

public record AiSimilarCandidate(string TicketId, float[]? Embedding, string? Model, string? Text);

public record AiSimilarMatch(string TicketId, double Score, bool IsDuplicate);

public record AiSimilarResponse(
    float[] Embedding, string Model, int Dimensions, double Threshold,
    int Compared, int Skipped, List<AiSimilarMatch> Matches);

/// <summary>The AI service could not be reached or gave an answer we could not use.</summary>
public class AiUnavailableException : Exception
{
    public AiUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// The Python AI service (CLAUDE.md section 6), seen from the API.
/// Every call can fail, and every caller decides what the fallback is - the demo must never
/// break because port 8000 is down.
/// </summary>
public interface IAiClient
{
    Task<AiAnalyzeResponse> AnalyzeAsync(string text, CancellationToken ct = default);
    Task<AiTranscript> TranscribeAsync(Stream audio, string fileName, string contentType, string? hint, CancellationToken ct = default);
    Task<AiTranscript> OcrAsync(Stream image, string fileName, string contentType, string? hint, CancellationToken ct = default);
    Task<AiSimilarResponse> SimilarAsync(string text, IReadOnlyList<AiSimilarCandidate> candidates, CancellationToken ct = default);
    Task<JsonElement> HealthAsync(CancellationToken ct = default);
}

public class AiClient : IAiClient
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly ILogger<AiClient> _log;

    public AiClient(HttpClient http, ILogger<AiClient> log)
    {
        _http = http;
        _log = log;
    }

    public Task<AiAnalyzeResponse> AnalyzeAsync(string text, CancellationToken ct = default) =>
        PostJsonAsync<AiAnalyzeResponse>("/ai/analyze", new { text }, ct);

    public Task<AiSimilarResponse> SimilarAsync(
        string text, IReadOnlyList<AiSimilarCandidate> candidates, CancellationToken ct = default) =>
        PostJsonAsync<AiSimilarResponse>("/ai/similar", new { text, candidates }, ct);

    public Task<AiTranscript> TranscribeAsync(
        Stream audio, string fileName, string contentType, string? hint, CancellationToken ct = default) =>
        PostFileAsync("/ai/transcribe", "audio", "recording.webm", audio, fileName, contentType, hint, ct);

    public Task<AiTranscript> OcrAsync(
        Stream image, string fileName, string contentType, string? hint, CancellationToken ct = default) =>
        PostFileAsync("/ai/ocr", "image", "scan.jpg", image, fileName, contentType, hint, ct);

    private async Task<AiTranscript> PostFileAsync(
        string path, string field, string defaultName,
        Stream audio, string fileName, string contentType, string? hint, CancellationToken ct)
    {
        // Copy into a byte array rather than wrapping the caller's stream: disposing the form
        // disposes a StreamContent AND the stream inside it, and the caller still needs it -
        // the voice endpoint saves the same recording to disk afterwards.
        using var copy = new MemoryStream();
        await audio.CopyToAsync(copy, ct);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(copy.ToArray());
        file.Headers.ContentType = MediaTypeHeaderValue.TryParse(contentType, out var parsed)
            ? parsed
            : new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, field, string.IsNullOrWhiteSpace(fileName) ? defaultName : fileName);
        if (!string.IsNullOrWhiteSpace(hint)) form.Add(new StringContent(hint), "hint");

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(path, form, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new AiUnavailableException("The AI service is not reachable.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync(ct);
                throw new AiUnavailableException($"{path} answered {(int)response.StatusCode}: {DetailOf(detail)}");
            }
            return await response.Content.ReadFromJsonAsync<AiTranscript>(Json, ct)
                ?? throw new AiUnavailableException("The AI service returned an empty answer.");
        }
    }

    public async Task<JsonElement> HealthAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            return await _http.GetFromJsonAsync<JsonElement>("/health", timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new AiUnavailableException("The AI service is not reachable.", ex);
        }
    }

    private async Task<T> PostJsonAsync<T>(string path, object body, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsJsonAsync(path, body, Json, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _log.LogWarning("AI service unreachable on {Path}: {Error}", path, ex.Message);
            throw new AiUnavailableException("The AI service is not reachable.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync(ct);
                _log.LogWarning("AI service {Path} answered {Status}: {Detail}", path, (int)response.StatusCode, Trim(detail));
                throw new AiUnavailableException($"The AI service answered {(int)response.StatusCode}.");
            }
            try
            {
                return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                    ?? throw new AiUnavailableException("The AI service returned an empty answer.");
            }
            catch (JsonException ex)
            {
                throw new AiUnavailableException("The AI service returned something that is not the expected JSON.", ex);
            }
        }
    }

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300];

    /// <summary>FastAPI errors look like {"detail": "..."}; pass the sentence on, not the JSON.</summary>
    private static string DetailOf(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
            {
                return Trim(d.GetString() ?? "");
            }
        }
        catch (JsonException) { }
        return Trim(body);
    }
}
