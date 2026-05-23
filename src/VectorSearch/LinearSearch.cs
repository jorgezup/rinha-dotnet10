using System.Runtime.CompilerServices;

namespace VectorSearch;

public sealed class LinearSearch
{
    private const int K = 5;

    private readonly float[] _vectors;
    private readonly byte[] _labels;
    private readonly int _count;

    public LinearSearch(float[] vectors, byte[] labels, int count)
    {
        _vectors = vectors;
        _labels = labels;
        _count = count;
    }

    public SearchResult Search(ReadOnlySpan<float> query)
    {
        Span<float> distances = stackalloc float[K];
        Span<byte> labels = stackalloc byte[K];

        for (var i = 0; i < K; i++)
        {
            distances[i] = float.MaxValue;
            labels[i] = 0;
        }

        var worst = float.MaxValue;
        var worstIndex = 0;

        for (var row = 0; row < _count; row++)
        {
            var distance = Distance(row * ReferenceLoader.Dimensions, query, worst);
            if (distance >= worst)
                continue;

            distances[worstIndex] = distance;
            labels[worstIndex] = _labels[row];
            FindWorst(distances, out worst, out worstIndex);
        }

        var fraudCount = 0;
        for (var i = 0; i < K; i++)
            fraudCount += labels[i];

        var fraudScore = (float)fraudCount / K;
        return new SearchResult(fraudScore, fraudScore < 0.6f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float Distance(int offset, ReadOnlySpan<float> query, float stopAt)
    {
        var sum = 0f;

        for (var i = 0; i < ReferenceLoader.Dimensions; i++)
        {
            var diff = _vectors[offset + i] - query[i];
            sum += diff * diff;
            if (sum >= stopAt)
                return sum;
        }

        return sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FindWorst(ReadOnlySpan<float> distances, out float worst, out int worstIndex)
    {
        worst = distances[0];
        worstIndex = 0;

        for (var i = 1; i < K; i++)
        {
            if (distances[i] <= worst)
                continue;

            worst = distances[i];
            worstIndex = i;
        }
    }
}
