using System.Text.Json.Serialization;

namespace RinhaApi;

/// <summary>
/// Incoming fraud-check request containing transaction, customer, merchant,
/// terminal, and optional last-transaction data.
/// </summary>
public sealed class TransactionRequest
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("transaction")]
    public TransactionData Transaction { get; set; } = new();

    [JsonPropertyName("customer")]
    public CustomerData Customer { get; set; } = new();

    [JsonPropertyName("merchant")]
    public MerchantData Merchant { get; set; } = new();

    [JsonPropertyName("terminal")]
    public TerminalData Terminal { get; set; } = new();

    [JsonPropertyName("last_transaction")]
    public LastTransactionData? LastTransaction { get; set; }
}

/// <summary>
/// Core transaction details: amount, installment count, and timestamp.
/// </summary>
public sealed class TransactionData
{
    [JsonPropertyName("amount")]
    public double Amount { get; set; }

    [JsonPropertyName("installments")]
    public int Installments { get; set; }

    /// <summary>ISO 8601 UTC timestamp of when the transaction was requested.</summary>
    [JsonPropertyName("requested_at")]
    public string RequestedAt { get; set; } = string.Empty;
}

/// <summary>
/// Customer profile aggregates used for risk scoring.
/// </summary>
public sealed class CustomerData
{
    [JsonPropertyName("avg_amount")]
    public double AvgAmount { get; set; }

    [JsonPropertyName("tx_count_24h")]
    public int TxCount24h { get; set; }

    [JsonPropertyName("known_merchants")]
    public List<string> KnownMerchants { get; set; } = [];
}

/// <summary>
/// Merchant information including MCC code and historical average.
/// </summary>
public sealed class MerchantData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("mcc")]
    public string Mcc { get; set; } = string.Empty;

    [JsonPropertyName("avg_amount")]
    public double AvgAmount { get; set; }
}

/// <summary>
/// Terminal context: online/card-present flags and distance from home.
/// </summary>
public sealed class TerminalData
{
    [JsonPropertyName("is_online")]
    public bool IsOnline { get; set; }

    [JsonPropertyName("card_present")]
    public bool CardPresent { get; set; }

    [JsonPropertyName("km_from_home")]
    public double KmFromHome { get; set; }
}

/// <summary>
/// Previous transaction metadata for velocity / distance checks.
/// </summary>
public sealed class LastTransactionData
{
    /// <summary>ISO 8601 UTC timestamp of the previous transaction.</summary>
    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = string.Empty;

    [JsonPropertyName("km_from_current")]
    public double KmFromCurrent { get; set; }
}

/// <summary>
/// Fraud-check response returned to the caller.
/// </summary>
public sealed class FraudResponse
{
    [JsonPropertyName("approved")]
    public bool Approved { get; set; }

    [JsonPropertyName("fraud_score")]
    public double FraudScore { get; set; }
}

/// <summary>
/// Source-generated JSON serializer context for Native AOT compatibility.
/// Registers all types that cross the JSON serialization boundary.
/// </summary>
[JsonSerializable(typeof(TransactionRequest))]
[JsonSerializable(typeof(FraudResponse))]
internal partial class AppJsonContext : JsonSerializerContext { }
