using System.Globalization;

namespace RinhaApi;

/// <summary>
/// Transforms a <see cref="TransactionRequest"/> into a 14-dimensional
/// normalized float vector suitable for vector similarity search.
/// </summary>
/// <remarks>
/// <para>
/// Each dimension is normalized to the [0, 1] range (clamped) except for
/// indices 5 and 6 which use -1 as a sentinel when no previous transaction
/// exists. This encoding lets the VectorSearch service perform efficient
/// nearest-neighbor lookups without further feature engineering.
/// </para>
/// <para>
/// The vectorization is allocation-free: it writes directly into a caller-
/// supplied <see cref="Span{T}"/> of length 14.
/// </para>
/// </remarks>
public static class Vectorizer
{
    /// <summary>Vector dimensionality produced by <see cref="Vectorize"/>.</summary>
    public const int Dimensions = 14;

    /// <summary>
    /// Hardcoded MCC risk scores. MCCs associated with gambling / high-risk
    /// categories score higher; grocery and department stores score lower.
    /// </summary>
    private static readonly Dictionary<string, float> MccRisk = new(10)
    {
        ["5411"] = 0.15f, // Grocery stores
        ["5812"] = 0.30f, // Restaurants
        ["5912"] = 0.20f, // Drug stores / pharmacies
        ["5944"] = 0.45f, // Jewelry stores
        ["7801"] = 0.80f, // Government-licensed gambling
        ["7802"] = 0.75f, // Horse/dog racing
        ["7995"] = 0.85f, // Gambling – general
        ["4511"] = 0.35f, // Airlines
        ["5311"] = 0.25f, // Department stores
        ["5999"] = 0.50f, // Miscellaneous retail
    };

    /// <summary>
    /// Clamp <paramref name="x"/> to the [0, 1] range.
    /// </summary>
    private static float Clamp(double x) => (float)Math.Min(Math.Max(x, 0.0), 1.0);

    /// <summary>
    /// Convert <see cref="DayOfWeek"/> (Sunday = 0 … Saturday = 6) to the
    /// ISO convention where Monday = 0, Sunday = 6.
    /// </summary>
    private static int DayOfWeekIso(DayOfWeek dow) => dow switch
    {
        DayOfWeek.Monday    => 0,
        DayOfWeek.Tuesday   => 1,
        DayOfWeek.Wednesday => 2,
        DayOfWeek.Thursday  => 3,
        DayOfWeek.Friday    => 4,
        DayOfWeek.Saturday  => 5,
        DayOfWeek.Sunday    => 6,
        _ => 0,
    };

    /// <summary>
    /// Vectorize a transaction request into 14 normalized float features.
    /// </summary>
    /// <param name="request">The incoming transaction request.</param>
    /// <param name="output">
    /// A span of at least 14 elements that will receive the feature vector.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="output"/> has fewer than 14 elements.
    /// </exception>
    public static void Vectorize(TransactionRequest request, Span<float> output)
    {
        if (output.Length < Dimensions)
            throw new ArgumentException($"Output span must have at least {Dimensions} elements.", nameof(output));

        var tx = request.Transaction;
        var cust = request.Customer;
        var merch = request.Merchant;
        var term = request.Terminal;
        var last = request.LastTransaction;

        // Parse the transaction timestamp once – used by multiple features.
        var requestedAt = DateTimeOffset.Parse(tx.RequestedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

        // [0] Normalized transaction amount (cap at 10 000).
        output[0] = Clamp(tx.Amount / 10_000.0);

        // [1] Normalized installment count (cap at 12).
        output[1] = Clamp(tx.Installments / 12.0);

        // [2] Amount ratio vs. customer average (cap at 10×).
        double avgAmount = cust.AvgAmount > 0 ? cust.AvgAmount : 1.0;
        output[2] = Clamp((tx.Amount / avgAmount) / 10.0);

        // [3] Hour of day (UTC), normalized to [0, 1].
        output[3] = (float)(requestedAt.UtcDateTime.Hour / 23.0);

        // [4] Day of week (Monday=0 … Sunday=6), normalized to [0, 1].
        output[4] = (float)(DayOfWeekIso(requestedAt.UtcDateTime.DayOfWeek) / 6.0);

        // [5] Minutes since last transaction, normalized (cap at 1440 = 1 day).
        //     Sentinel -1 when no previous transaction exists.
        if (last is not null)
        {
            var lastTs = DateTimeOffset.Parse(last.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            double minutesSinceLast = (requestedAt - lastTs).TotalMinutes;
            output[5] = Clamp(minutesSinceLast / 1440.0);
        }
        else
        {
            output[5] = -1f;
        }

        // [6] Distance from last transaction location (cap at 1000 km).
        //     Sentinel -1 when no previous transaction exists.
        output[6] = last is not null ? Clamp(last.KmFromCurrent / 1000.0) : -1f;

        // [7] Distance from customer home (cap at 1000 km).
        output[7] = Clamp(term.KmFromHome / 1000.0);

        // [8] Transaction count in last 24h (cap at 20).
        output[8] = Clamp(cust.TxCount24h / 20.0);

        // [9] Online flag.
        output[9] = term.IsOnline ? 1f : 0f;

        // [10] Card-present flag.
        output[10] = term.CardPresent ? 1f : 0f;

        // [11] New-merchant flag: 1 if the merchant is unknown to the customer.
        bool isKnown = cust.KnownMerchants is not null && cust.KnownMerchants.Contains(merch.Id);
        output[11] = isKnown ? 0f : 1f;

        // [12] MCC risk score (default 0.5 for unknown codes).
        output[12] = MccRisk.TryGetValue(merch.Mcc, out float mccRisk) ? mccRisk : 0.5f;

        // [13] Merchant average amount, normalized (cap at 10 000).
        output[13] = Clamp(merch.AvgAmount / 10_000.0);
    }
}
