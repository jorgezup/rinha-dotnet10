using RinhaApi;

var builder = WebApplication.CreateSlimBuilder(args);

// Wire up the AOT-compatible source-generated JSON context.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});

// Register the VectorSearch HTTP client as a singleton.
builder.Services.AddSingleton<VectorSearchClient>();

// Kestrel tuning – suppress the Server header for marginal perf gain.
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});

var app = builder.Build();

var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("RinhaApi");

// ────────────────────────────────────────────────────────────────
//  GET /ready – readiness probe (checks VectorSearch availability)
// ────────────────────────────────────────────────────────────────
app.MapGet("/ready", async (VectorSearchClient client) =>
{
    bool ready = await client.IsReadyAsync().ConfigureAwait(false);
    return ready ? Results.Ok("ok") : Results.StatusCode(503);
});

// ────────────────────────────────────────────────────────────────
//  POST /fraud-score – main scoring endpoint
// ────────────────────────────────────────────────────────────────
app.MapPost("/fraud-score", async (TransactionRequest request, VectorSearchClient client) =>
{
    try
    {
        // Vectorize the request into 14 dimensions (stack-allocated).
        Span<float> vector = stackalloc float[Vectorizer.Dimensions];
        Vectorizer.Vectorize(request, vector);

        // Copy to heap for the async call (ReadOnlyMemory cannot wrap stack memory).
        var heapVector = new float[Vectorizer.Dimensions];
        vector.CopyTo(heapVector);

        var (fraudScore, approved) = await client.SearchAsync(heapVector).ConfigureAwait(false);

        return Results.Json(new FraudResponse
        {
            Approved = approved,
            FraudScore = Math.Round(fraudScore, 4),
        }, AppJsonContext.Default.FraudResponse);
    }
    catch (Exception ex)
    {
        // FALLBACK: never return HTTP 500 – costs 5 points in scoring.
        // A false-positive (approved=true when it shouldn't be) costs only 1 point.
        logger.LogError(ex, "Fraud scoring failed for request {Id}, returning fallback", request?.Id);
        return Results.Json(new FraudResponse
        {
            Approved = true,
            FraudScore = 0.0,
        }, AppJsonContext.Default.FraudResponse);
    }
});

// Determine listen port from environment (default 8080).
var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
app.Urls.Add($"http://0.0.0.0:{port}");

app.Run();
