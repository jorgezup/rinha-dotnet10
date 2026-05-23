using System.Text.Json.Serialization;

namespace VectorSearch;

/// <summary>
/// Represents a single reference entry deserialized from the references JSON file.
/// Each entry contains a 14-dimensional feature vector and a classification label.
/// </summary>
public struct ReferenceEntry
{
    /// <summary>
    /// The 14-dimensional feature vector for this reference point.
    /// </summary>
    [JsonPropertyName("vector")]
    public float[] Vector { get; set; }

    /// <summary>
    /// The classification label: "fraud" or "legit".
    /// </summary>
    [JsonPropertyName("label")]
    public string Label { get; set; }
}

/// <summary>
/// Result of a KNN vector search, containing the fraud probability score
/// and the approval decision.
/// </summary>
public readonly struct SearchResult
{
    /// <summary>
    /// Fraction of K nearest neighbors labeled as fraud (0.0 to 1.0).
    /// </summary>
    public float FraudScore { get; }

    /// <summary>
    /// Whether the transaction is approved (true if FraudScore &lt; 0.6).
    /// </summary>
    public bool Approved { get; }

    public SearchResult(float fraudScore, bool approved)
    {
        FraudScore = fraudScore;
        Approved = approved;
    }
}

/// <summary>
/// JSON source generator context for AOT-compatible serialization.
/// </summary>
[JsonSerializable(typeof(ReferenceEntry))]
[JsonSerializable(typeof(ReferenceEntry[]))]
[JsonSerializable(typeof(SearchResult))]
internal partial class VectorSearchJsonContext : JsonSerializerContext
{
}
