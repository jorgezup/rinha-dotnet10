using System.IO.Compression;
using System.Text.Json;

namespace VectorSearch;

/// <summary>
/// Loads reference vectors from a gzipped JSON file using streaming parsing
/// for memory efficiency.
/// </summary>
public static class ReferenceLoader
{
    public const int Dimensions = 14;

    /// <summary>
    /// Initial capacity for the vectors buffer (3 million vectors × 14 floats each).
    /// </summary>
    private const int InitialCapacity = 3_000_000;

    /// <summary>
    /// Loads reference vectors from a gzipped JSON file.
    /// </summary>
    /// <returns>
    /// A tuple of (flat float[] vectors, byte[] labels where 0=legit/1=fraud, int count).
    /// </returns>
    public static (float[] Vectors, byte[] Labels, int Count) Load()
    {
        var path = Environment.GetEnvironmentVariable("REFERENCES_PATH")
                   ?? "/data/references.json.gz";

        Console.WriteLine($"Loading references from: {path}");

        using var fileStream = File.OpenRead(path);
        using Stream inputStream = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? new GZipStream(fileStream, CompressionMode.Decompress)
            : fileStream;
        using var bufferedStream = new BufferedStream(inputStream, 1024 * 1024);

        var vectors = new float[InitialCapacity * Dimensions];
        var labels = new byte[InitialCapacity];
        var count = 0;

        // Buffer for streaming JSON reading
        var buffer = new byte[1024 * 64];
        var jsonState = new JsonReaderState(new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        });

        // Temp storage for current entry being parsed
        var currentVector = new float[Dimensions];
        var currentVectorIdx = 0;
        var currentLabel = (byte)0;
        var inVector = false;
        var inObject = false;
        var lastPropertyName = string.Empty;

        int leftover = 0;

        while (true)
        {
            var bytesRead = bufferedStream.Read(buffer, leftover, buffer.Length - leftover);
            var totalBytes = leftover + bytesRead;
            var isFinal = bytesRead == 0;

            if (totalBytes == 0)
                break;

            var span = new ReadOnlySpan<byte>(buffer, 0, totalBytes);
            var reader = new Utf8JsonReader(span, isFinal, jsonState);

            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        inObject = true;
                        currentVectorIdx = 0;
                        currentLabel = 0;
                        break;

                    case JsonTokenType.EndObject:
                        if (inObject)
                        {
                            // Ensure capacity
                            if (count >= labels.Length)
                            {
                                var newCapacity = labels.Length * 2;
                                Array.Resize(ref labels, newCapacity);
                                Array.Resize(ref vectors, newCapacity * Dimensions);
                            }

                            var offset = count * Dimensions;
                            for (var d = 0; d < Dimensions; d++)
                                vectors[offset + d] = currentVector[d];

                            labels[count] = currentLabel;
                            count++;

                            if (count % 100_000 == 0)
                                Console.WriteLine($"  Loaded {count:N0} vectors...");

                            inObject = false;
                        }
                        break;

                    case JsonTokenType.PropertyName:
                        lastPropertyName = reader.GetString()!;
                        break;

                    case JsonTokenType.StartArray:
                        if (lastPropertyName == "vector")
                        {
                            inVector = true;
                            currentVectorIdx = 0;
                        }
                        break;

                    case JsonTokenType.EndArray:
                        inVector = false;
                        break;

                    case JsonTokenType.Number:
                        if (inVector && currentVectorIdx < Dimensions)
                        {
                            currentVector[currentVectorIdx++] = reader.GetSingle();
                        }
                        break;

                    case JsonTokenType.String:
                        if (lastPropertyName == "label")
                        {
                            var labelSpan = reader.ValueSpan;
                            // "fraud" starts with 'f', "legit" starts with 'l'
                            currentLabel = (byte)(labelSpan.Length > 0 && labelSpan[0] == (byte)'f' ? 1 : 0);
                        }
                        break;
                }
            }

            jsonState = reader.CurrentState;

            // Handle unconsumed bytes
            var consumed = (int)reader.BytesConsumed;
            leftover = totalBytes - consumed;
            if (leftover > 0)
            {
                Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
            }

            if (isFinal)
                break;
        }

        Console.WriteLine($"  Finished loading {count:N0} vectors ({Dimensions}D)");

        return (vectors, labels, count);
    }
}
