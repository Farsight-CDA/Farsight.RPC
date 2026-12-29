using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Farsight.Chains;

/// <summary>
/// Provides access to the metadata of SVM chains. EVM chains are listed in <see cref="EvmChainRegistry"/>.
/// </summary>
public static class SvmChainRegistry
{
    /// <summary>
    /// Returns metadata for all SVM chains.
    /// </summary>
    public static ImmutableArray<SvmChainMetadata> Chains { get; } = [
        new SvmChainMetadata("Solana"),
    ];

    /// <summary>
    /// Checks if the given chain name matches a registered SVM chain using a case-insensitive comparison.
    /// </summary>
    public static bool IsRegisteredChain(string chainName)
        => TryGetChain(chainName, out _);

    /// <summary>
    /// Tries to get metadata for the given SVM chain name using a case-insensitive comparison.
    /// </summary>
    public static bool TryGetChain(string? chainName, [NotNullWhen(true)] out SvmChainMetadata? chain)
    {
        chain = Chains.FirstOrDefault(x => x.Name.Equals(chainName, StringComparison.OrdinalIgnoreCase));
        return chain is not null;
    }
}
