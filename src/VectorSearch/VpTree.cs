using System.Runtime.CompilerServices;

namespace VectorSearch;

/// <summary>
/// Vantage-Point Tree for exact K-nearest neighbor search in high-dimensional space.
/// Uses squared Euclidean distance on 14-dimensional vectors.
/// </summary>
public sealed class VpTree
{
    /// <summary>Flat array of all vectors, each occupying <see cref="_dims"/> floats.</summary>
    private readonly float[] _vectors;

    /// <summary>Label for each vector: 0 = legit, 1 = fraud.</summary>
    private readonly byte[] _labels;

    /// <summary>Total number of vectors.</summary>
    private readonly int _count;

    /// <summary>Dimensionality per vector.</summary>
    private readonly int _dims;

    /// <summary>Permutation array reordered during tree construction.</summary>
    private readonly int[] _indices;

    /// <summary>Median distance (radius) at each vantage-point node.</summary>
    private readonly float[] _radii;

    /// <summary>Temporary distance buffer used during tree construction.</summary>
    private float[] _buildDists;

    /// <summary>RNG for vantage-point selection.</summary>
    private readonly Random _rng;

    /// <summary>
    /// Initializes a new VP-Tree over the given flat vector array.
    /// </summary>
    /// <param name="vectors">Flat float array: N × dims contiguous floats.</param>
    /// <param name="labels">Label per vector (0=legit, 1=fraud).</param>
    /// <param name="count">Number of vectors.</param>
    /// <param name="dims">Dimensionality per vector.</param>
    public VpTree(float[] vectors, byte[] labels, int count, int dims = ReferenceLoader.Dimensions)
    {
        _vectors = vectors;
        _labels = labels;
        _count = count;
        _dims = dims;
        _indices = new int[count];
        _radii = new float[count];
        _buildDists = new float[count];
        _rng = new Random(42);

        for (var i = 0; i < count; i++)
            _indices[i] = i;
    }

    /// <summary>
    /// Builds the VP-Tree in O(N log N) time using in-place quickselect partitioning.
    /// </summary>
    public void Build()
    {
        BuildRecursive(0, _count - 1);
        _buildDists = Array.Empty<float>(); // Free build-time memory
    }

    /// <summary>
    /// Recursively builds the VP-Tree by selecting vantage points
    /// and partitioning around median distances.
    /// </summary>
    private void BuildRecursive(int lo, int hi)
    {
        if (lo >= hi)
            return;

        // Pick a random vantage point and swap it to position lo
        var vpPos = _rng.Next(lo, hi + 1);
        (_indices[lo], _indices[vpPos]) = (_indices[vpPos], _indices[lo]);

        var vpIdx = _indices[lo];
        var vpSpan = GetVector(vpIdx);

        // Compute distances from vantage point to all other points in range
        for (var i = lo + 1; i <= hi; i++)
        {
            _buildDists[i] = EuclideanDistance(vpSpan, GetVector(_indices[i]));
        }

        // Find median position and partition around it
        var mid = (lo + 1 + hi) / 2;
        QuickSelect(lo + 1, hi, mid);
        _radii[lo] = _buildDists[mid];

        // Recurse on inside (dist <= median) and outside (dist > median)
        BuildRecursive(lo + 1, mid);
        BuildRecursive(mid + 1, hi);
    }

    /// <summary>
    /// Quickselect algorithm that partitions _indices[] and _buildDists[] in sync
    /// so that the element at position k is in its correct sorted position.
    /// </summary>
    private void QuickSelect(int lo, int hi, int k)
    {
        while (lo < hi)
        {
            // Use median-of-three pivot selection
            var pivotIdx = MedianOfThree(lo, hi);
            pivotIdx = Partition(lo, hi, pivotIdx);

            if (pivotIdx == k)
                return;
            if (k < pivotIdx)
                hi = pivotIdx - 1;
            else
                lo = pivotIdx + 1;
        }
    }

    /// <summary>
    /// Returns the index of the median value among lo, mid, hi in _buildDists.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int MedianOfThree(int lo, int hi)
    {
        var mid = lo + (hi - lo) / 2;
        var a = _buildDists[lo];
        var b = _buildDists[mid];
        var c = _buildDists[hi];

        if (a <= b)
            return b <= c ? mid : (a <= c ? hi : lo);
        return a <= c ? lo : (b <= c ? hi : mid);
    }

    /// <summary>
    /// Lomuto-style partition, keeping _indices and _buildDists in sync.
    /// </summary>
    private int Partition(int lo, int hi, int pivotIdx)
    {
        var pivotDist = _buildDists[pivotIdx];

        // Move pivot to end
        (_buildDists[pivotIdx], _buildDists[hi]) = (_buildDists[hi], _buildDists[pivotIdx]);
        (_indices[pivotIdx], _indices[hi]) = (_indices[hi], _indices[pivotIdx]);

        var storeIdx = lo;
        for (var i = lo; i < hi; i++)
        {
            if (_buildDists[i] < pivotDist)
            {
                (_buildDists[i], _buildDists[storeIdx]) = (_buildDists[storeIdx], _buildDists[i]);
                (_indices[i], _indices[storeIdx]) = (_indices[storeIdx], _indices[i]);
                storeIdx++;
            }
        }

        // Move pivot to final position
        (_buildDists[hi], _buildDists[storeIdx]) = (_buildDists[storeIdx], _buildDists[hi]);
        (_indices[hi], _indices[storeIdx]) = (_indices[storeIdx], _indices[hi]);

        return storeIdx;
    }

    /// <summary>
    /// Performs KNN search (K=5) and returns the fraud score and approval decision.
    /// </summary>
    /// <param name="query">The 16-dim padded query vector.</param>
    /// <param name="k">Number of nearest neighbors to find (default 5).</param>
    /// <returns>A SearchResult with the fraud score and approval flag.</returns>
    public SearchResult Search(ReadOnlySpan<float> query, int k = 5)
    {
        var heap = new MaxHeap(k);
        SearchRecursive(0, _count - 1, query, ref heap);

        // Compute fraud score from k nearest neighbors
        var fraudCount = 0;
        for (var i = 0; i < heap.Count; i++)
        {
            if (_labels[heap.Entries[i].Index] == 1)
                fraudCount++;
        }

        var fraudScore = (float)fraudCount / heap.Count;
        var approved = fraudScore < 0.6f;

        return new SearchResult(fraudScore, approved);
    }

    /// <summary>
    /// Recursively searches the VP-Tree, pruning branches using the triangle inequality.
    /// </summary>
    private void SearchRecursive(int lo, int hi, ReadOnlySpan<float> query, ref MaxHeap heap)
    {
        if (lo > hi)
            return;

        var vpIdx = _indices[lo];
        var dist = EuclideanDistance(query, GetVector(vpIdx));

        // Add current vantage point as candidate
        if (heap.Count < heap.Capacity || dist < heap.WorstDist)
        {
            heap.AddOrReplace(vpIdx, dist);
        }

        if (lo == hi)
            return;

        var mid = (lo + 1 + hi) / 2;
        var mu = _radii[lo];

        if (dist <= mu)
        {
            // Query is inside the radius — search inside first
            SearchRecursive(lo + 1, mid, query, ref heap);
            // Check outside only if it could contain closer neighbors
            if (dist + heap.WorstDist >= mu)
                SearchRecursive(mid + 1, hi, query, ref heap);
        }
        else
        {
            // Query is outside the radius — search outside first
            SearchRecursive(mid + 1, hi, query, ref heap);
            // Check inside only if it could contain closer neighbors
            if (dist - heap.WorstDist <= mu)
                SearchRecursive(lo + 1, mid, query, ref heap);
        }
    }

    /// <summary>
    /// Gets a ReadOnlySpan over the vector at the given original index.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ReadOnlySpan<float> GetVector(int index)
    {
        return _vectors.AsSpan(index * _dims, _dims);
    }

    /// <summary>
    /// Computes squared Euclidean distance. The square root is intentionally
    /// skipped because only distance ordering is needed for KNN.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EuclideanDistance(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var sum = 0f;
        for (var i = 0; i < a.Length; i++)
        {
            var diff = a[i] - b[i];
            sum += diff * diff;
        }

        return sum;
    }

    /// <summary>
    /// Fixed-size max-heap for tracking K nearest neighbors.
    /// The worst (farthest) neighbor is always at position 0.
    /// </summary>
    public struct MaxHeap
    {
        /// <summary>
        /// A single heap entry: original vector index and distance from query.
        /// </summary>
        public struct Entry
        {
            public int Index;
            public float Distance;
        }

        /// <summary>Heap storage.</summary>
        public readonly Entry[] Entries;

        /// <summary>Maximum number of entries (K).</summary>
        public readonly int Capacity;

        /// <summary>Current number of entries in the heap.</summary>
        public int Count;

        /// <summary>
        /// Distance of the farthest neighbor currently in the heap.
        /// Returns float.MaxValue if the heap is not yet full.
        /// </summary>
        public float WorstDist
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Count < Capacity ? float.MaxValue : Entries[0].Distance;
        }

        /// <summary>
        /// Creates a new max-heap with the given capacity.
        /// </summary>
        public MaxHeap(int capacity)
        {
            Capacity = capacity;
            Entries = new Entry[capacity];
            Count = 0;
        }

        /// <summary>
        /// Adds a new neighbor or replaces the worst if the heap is full
        /// and the new distance is better.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddOrReplace(int index, float distance)
        {
            if (Count < Capacity)
            {
                Entries[Count] = new Entry { Index = index, Distance = distance };
                Count++;
                if (Count == Capacity)
                    BuildHeap();
            }
            else if (distance < Entries[0].Distance)
            {
                Entries[0] = new Entry { Index = index, Distance = distance };
                SiftDown(0);
            }
        }

        /// <summary>
        /// Builds the max-heap from the current unordered entries.
        /// </summary>
        private void BuildHeap()
        {
            for (var i = Count / 2 - 1; i >= 0; i--)
                SiftDown(i);
        }

        /// <summary>
        /// Restores the max-heap property by sifting down from the given index.
        /// </summary>
        private void SiftDown(int i)
        {
            while (true)
            {
                var largest = i;
                var left = 2 * i + 1;
                var right = 2 * i + 2;

                if (left < Count && Entries[left].Distance > Entries[largest].Distance)
                    largest = left;
                if (right < Count && Entries[right].Distance > Entries[largest].Distance)
                    largest = right;

                if (largest == i)
                    break;

                (Entries[i], Entries[largest]) = (Entries[largest], Entries[i]);
                i = largest;
            }
        }
    }
}
