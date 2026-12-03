using System.Text.Json.Serialization;

namespace Farsight.Chains;

/// <summary>
/// Describes how quickly blocks on a chain become irreversible.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<FinalityType>))]
public enum FinalityType
{
    /// <summary>
    /// Finality takes minutes or depends on another chain, e.g. Ethereum or rollups.
    /// </summary>
    Slow,

    /// <summary>
    /// The latest block can still change, but finality follows within a few blocks. Query the finalized block tag for final data.
    /// </summary>
    Fast,

    /// <summary>
    /// The latest block is already final.
    /// </summary>
    Instant
}
