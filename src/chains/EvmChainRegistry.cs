using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Farsight.Chains;

/// <summary>
/// Provides access to the embedded metadata of EVM chains. SVM chains are listed in <see cref="SvmChainRegistry"/>.
/// </summary>
public static class EvmChainRegistry
{
    private static readonly Assembly _assembly = typeof(EvmChainRegistry).Assembly;

    /// <summary>
    /// Returns metadata for all EVM chains.
    /// </summary>
    public static ImmutableArray<EvmChainMetadata> Chains { get; } = GetAllChains();

    /// <summary>
    /// Checks if the given chain name matches a registered chain in the registry.
    /// </summary>
    /// <param name="chainName"></param>
    /// <returns></returns>
    public static bool IsRegisteredChain(string chainName)
        => TryGetChain(chainName, out _);

    /// <summary>
    /// Tries to get metadata for the given chain name using a case-insensitive comparison.
    /// </summary>
    public static bool TryGetChain(string? chainName, [NotNullWhen(true)] out EvmChainMetadata? chain)
    {
        foreach(var candidate in Chains)
        {
            if(candidate.Name.Equals(chainName, StringComparison.OrdinalIgnoreCase))
            {
                chain = candidate;
                return true;
            }
        }

        chain = null;
        return false;
    }

    private static ImmutableArray<EvmChainMetadata> GetAllChains()
    {
        string resourceNamespace = typeof(EvmChainRegistry).Namespace
            ?? throw new InvalidOperationException("Missing EvmChainRegistry Namespace");
        string[] resourceNames = [.. _assembly
            .GetManifestResourceNames()
            .Where(name => name.StartsWith(resourceNamespace, StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal))
        ];
        var chains = new EvmChainMetadata[resourceNames.Length];
        for(int i = 0; i < resourceNames.Length; i++)
        {
            string resourceName = resourceNames[i];
            using var stream = _assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Embedded chain resource '{resourceName}' was not found.");

            chains[i] = JsonSerializer.Deserialize(stream, ChainsJsonContext.Default.EvmChainMetadata)
                ?? throw new InvalidOperationException($"Resource '{resourceName}' could not be deserialized.");
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(chains);
    }
}
