using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VectorSearch;

// --- Configuration ---
var port = int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var p) ? p : 8081;

var builder = WebApplication.CreateSlimBuilder(args);

builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.AllowSynchronousIO = true;
    k.ListenAnyIP(port);
});

var app = builder.Build();

// --- Startup: Load data and build search index ---
var ready = false;
LinearSearch? search = null;

Console.WriteLine("Loading references...");
var sw = System.Diagnostics.Stopwatch.StartNew();
var (vectors, labels, count) = ReferenceLoader.Load();
sw.Stop();
Console.WriteLine($"Loaded {count:N0} vectors in {sw.Elapsed.TotalSeconds:F2}s");

Console.WriteLine("Building linear search index...");
sw.Restart();
search = new LinearSearch(vectors, labels, count);
sw.Stop();
Console.WriteLine($"Linear search index built in {sw.Elapsed.TotalSeconds:F2}s");

ready = true;
Console.WriteLine($"Ready! Loaded {count:N0} vectors. Listening on port {port}");

// --- Endpoints ---

/// <summary>
/// Health/readiness check endpoint.
/// Returns 200 if the service is ready, 503 otherwise.
/// </summary>
app.MapGet("/ready", () =>
{
    return ready ? Results.Ok() : Results.StatusCode(503);
});

/// <summary>
/// Vector search endpoint.
/// Receives 56 bytes (14 × float32) as raw binary request body,
/// performs KNN search, and returns 5 bytes
/// (4-byte float fraud_score + 1-byte approved flag).
/// </summary>
app.MapPost("/search", async (HttpContext ctx) =>
{
    const int inputDims = 14;
    const int inputBytes = inputDims * sizeof(float); // 56 bytes
    const int outputBytes = sizeof(float) + sizeof(byte); // 5 bytes

    // Read 56 bytes of raw binary input (14 floats)
    var inputBuffer = new byte[inputBytes];
    var totalRead = 0;
    while (totalRead < inputBytes)
    {
        var bytesRead = await ctx.Request.Body.ReadAsync(
            inputBuffer, totalRead, inputBytes - totalRead);
        if (bytesRead == 0)
            break;
        totalRead += bytesRead;
    }

    if (totalRead < inputBytes)
    {
        ctx.Response.StatusCode = 400;
        return;
    }

    Span<float> query = stackalloc float[inputDims];
    MemoryMarshal.Cast<byte, float>(inputBuffer.AsSpan(0, inputBytes)).CopyTo(query);

    // Perform KNN search
    var result = search!.Search(query);

    // Write 5-byte binary response: 4-byte float + 1-byte bool
    var outputBuffer = new byte[outputBytes];
    Unsafe.WriteUnaligned(ref outputBuffer[0], result.FraudScore);
    outputBuffer[4] = result.Approved ? (byte)1 : (byte)0;

    ctx.Response.ContentType = "application/octet-stream";
    ctx.Response.ContentLength = outputBytes;
    await ctx.Response.Body.WriteAsync(outputBuffer);
});

app.Run();
