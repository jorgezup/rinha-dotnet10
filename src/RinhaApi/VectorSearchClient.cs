using System.Buffers.Binary;
using System.Net;

namespace RinhaApi;

/// <summary>
/// HTTP client for the VectorSearch gRPC-like binary service.
/// Sends 14 floats (56 bytes, little-endian) and receives 5 bytes
/// (float fraud_score + byte approved).
/// </summary>
/// <remarks>
/// The client is designed to be registered as a singleton and reuses a
/// single <see cref="HttpClient"/> with connection pooling for minimal
/// latency on the hot path.
/// </remarks>
public sealed class VectorSearchClient : IDisposable
{
    /// <summary>Size of the request payload: 14 × 4 bytes per float.</summary>
    private const int RequestSize = Vectorizer.Dimensions * sizeof(float);

    /// <summary>Size of the response payload: 4-byte float + 1-byte bool.</summary>
    private const int ResponseSize = 5;

    private readonly HttpClient _http;
    private readonly string _searchUrl;
    private readonly string _readyUrl;
    private readonly ILogger<VectorSearchClient> _logger;

    /// <summary>
    /// Initialises the client, reading the VectorSearch base URL from the
    /// <c>VECTOR_SEARCH_URL</c> environment variable (default:
    /// <c>http://vector-search:8081</c>).
    /// </summary>
    public VectorSearchClient(ILogger<VectorSearchClient> logger)
    {
        _logger = logger;

        string baseUrl = Environment.GetEnvironmentVariable("VECTOR_SEARCH_URL")
                         ?? "http://vector-search:8081";
        baseUrl = baseUrl.TrimEnd('/');
        _searchUrl = $"{baseUrl}/search";
        _readyUrl = $"{baseUrl}/ready";

        var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = 64,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            EnableMultipleHttp2Connections = true,
        };

        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(5),
        };
    }

    /// <summary>
    /// Sends a 14-dimensional vector to the VectorSearch service and
    /// returns the fraud score and approval decision.
    /// </summary>
    /// <param name="vector">
    /// Read-only memory containing exactly 14 float features.
    /// </param>
    /// <returns>
    /// A tuple of (<c>fraudScore</c>, <c>approved</c>) returned by the
    /// search service.
    /// </returns>
    public async Task<(float fraudScore, bool approved)> SearchAsync(ReadOnlyMemory<float> vector)
    {
        // Serialise the 14 floats into 56 bytes (little-endian).
        var requestBytes = new byte[RequestSize];
        var span = vector.Span;
        for (int i = 0; i < Vectorizer.Dimensions; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(
                requestBytes.AsSpan(i * sizeof(float)),
                span[i]);
        }

        using var content = new ByteArrayContent(requestBytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");

        using var response = await _http.PostAsync(_searchUrl, content).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var responseBytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        if (responseBytes.Length < ResponseSize)
            throw new InvalidOperationException($"VectorSearch returned {responseBytes.Length} bytes, expected {ResponseSize}.");

        float fraudScore = BinaryPrimitives.ReadSingleLittleEndian(responseBytes.AsSpan(0));
        bool approved = responseBytes[4] != 0;

        return (fraudScore, approved);
    }

    /// <summary>
    /// Checks whether the VectorSearch service is ready to accept requests.
    /// </summary>
    /// <returns><c>true</c> if the service returned HTTP 200; otherwise <c>false</c>.</returns>
    public async Task<bool> IsReadyAsync()
    {
        try
        {
            using var response = await _http.GetAsync(_readyUrl).ConfigureAwait(false);
            return response.StatusCode == HttpStatusCode.OK;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "VectorSearch readiness check failed");
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _http.Dispose();
    }
}
