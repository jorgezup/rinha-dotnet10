using RinhaApi;
using VectorSearch;

Run("vectorizes legit example", VectorizesLegitExample);
Run("vectorizes fraud example", VectorizesFraudExample);
Run("searches exact nearest neighbors", SearchesExactNearestNeighbors);
Run("linear search matches nearest neighbors", LinearSearchMatchesNearestNeighbors);
Run("loads plain json references", LoadsPlainJsonReferences);

static void Run(string name, Action test)
{
    try
    {
        test();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
        Environment.ExitCode = 1;
    }
}

static void VectorizesLegitExample()
{
    var request = new TransactionRequest
    {
        Id = "tx-1329056812",
        Transaction = new TransactionData { Amount = 41.12, Installments = 2, RequestedAt = "2026-03-11T18:45:53Z" },
        Customer = new CustomerData { AvgAmount = 82.24, TxCount24h = 3, KnownMerchants = ["MERC-003", "MERC-016"] },
        Merchant = new MerchantData { Id = "MERC-016", Mcc = "5411", AvgAmount = 60.25 },
        Terminal = new TerminalData { IsOnline = false, CardPresent = true, KmFromHome = 29.23 },
        LastTransaction = null
    };

    AssertVector(request, [0.0041f, 0.1667f, 0.05f, 0.7826f, 0.3333f, -1f, -1f, 0.0292f, 0.15f, 0f, 1f, 0f, 0.15f, 0.006f]);
}

static void VectorizesFraudExample()
{
    var request = new TransactionRequest
    {
        Id = "tx-3330991687",
        Transaction = new TransactionData { Amount = 9505.97, Installments = 10, RequestedAt = "2026-03-14T05:15:12Z" },
        Customer = new CustomerData { AvgAmount = 81.28, TxCount24h = 20, KnownMerchants = ["MERC-008", "MERC-007", "MERC-005"] },
        Merchant = new MerchantData { Id = "MERC-068", Mcc = "7802", AvgAmount = 54.86 },
        Terminal = new TerminalData { IsOnline = false, CardPresent = true, KmFromHome = 952.27 },
        LastTransaction = null
    };

    AssertVector(request, [0.9506f, 0.8333f, 1f, 0.2174f, 0.8333f, -1f, -1f, 0.9523f, 1f, 0f, 1f, 1f, 0.75f, 0.0055f]);
}

static void SearchesExactNearestNeighbors()
{
    var vectors = new float[6 * ReferenceLoader.Dimensions];
    var labels = new byte[] { 0, 0, 1, 1, 1, 0 };
    Set(vectors, 0, 0.00f);
    Set(vectors, 1, 0.10f);
    Set(vectors, 2, 0.20f);
    Set(vectors, 3, 0.30f);
    Set(vectors, 4, 0.40f);
    Set(vectors, 5, 0.90f);

    var tree = new VpTree(vectors, labels, labels.Length);
    tree.Build();

    Span<float> query = stackalloc float[ReferenceLoader.Dimensions];
    query[0] = 0.25f;
    var result = tree.Search(query);

    AssertNear(result.FraudScore, 0.6f, 0.0001f, "fraud score");
    if (result.Approved)
        throw new InvalidOperationException("expected approval=false at score 0.6");
}

static void LinearSearchMatchesNearestNeighbors()
{
    var vectors = new float[6 * ReferenceLoader.Dimensions];
    var labels = new byte[] { 0, 0, 1, 1, 1, 0 };
    Set(vectors, 0, 0.00f);
    Set(vectors, 1, 0.10f);
    Set(vectors, 2, 0.20f);
    Set(vectors, 3, 0.30f);
    Set(vectors, 4, 0.40f);
    Set(vectors, 5, 0.90f);

    var search = new LinearSearch(vectors, labels, labels.Length);

    Span<float> query = stackalloc float[ReferenceLoader.Dimensions];
    query[0] = 0.25f;
    var result = search.Search(query);

    AssertNear(result.FraudScore, 0.6f, 0.0001f, "fraud score");
    if (result.Approved)
        throw new InvalidOperationException("expected approval=false at score 0.6");
}

static void LoadsPlainJsonReferences()
{
    var previous = Environment.GetEnvironmentVariable("REFERENCES_PATH");
    Environment.SetEnvironmentVariable("REFERENCES_PATH", "rinha-de-backend-2026/resources/example-references.json");
    try
    {
        var (vectors, labels, count) = ReferenceLoader.Load();
        if (count <= 0)
            throw new InvalidOperationException("expected at least one reference");
        if (vectors[0] == 0f || labels.Length < count)
            throw new InvalidOperationException("loader returned invalid vectors or labels");
    }
    finally
    {
        Environment.SetEnvironmentVariable("REFERENCES_PATH", previous);
    }
}

static void Set(float[] vectors, int row, float value)
{
    vectors[row * ReferenceLoader.Dimensions] = value;
}

static void AssertVector(TransactionRequest request, float[] expected)
{
    Span<float> actual = stackalloc float[Vectorizer.Dimensions];
    Vectorizer.Vectorize(request, actual);

    for (var i = 0; i < expected.Length; i++)
        AssertNear(actual[i], expected[i], 0.0001f, $"dimension {i}");
}

static void AssertNear(float actual, float expected, float tolerance, string name)
{
    if (MathF.Abs(actual - expected) > tolerance)
        throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
}
