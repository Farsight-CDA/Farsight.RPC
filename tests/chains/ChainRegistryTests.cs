using Xunit;

namespace Farsight.Chains.Tests;

public sealed class ChainRegistryTests
{
    [Fact]
    public void GetAllChains_ShouldReturnChains()
        => Assert.NotEmpty(ChainRegistry.Chains);

    [Fact]
    public void GetAllChains_ShouldHaveDefinedFinality()
        => Assert.All(ChainRegistry.Chains, chain => Assert.True(Enum.IsDefined(chain.Finality), chain.Name));

    [Fact]
    public void GetAllChains_ShouldHaveTransactionGasLimit()
        => Assert.All(ChainRegistry.Chains, chain => Assert.True(chain.TransactionGasLimit > 0, chain.Name));

    [Fact]
    public void GetAllChains_NativeCurrencyWithoutBalance_ShouldHaveNoTokens()
        => Assert.All(
            ChainRegistry.Chains.Where(chain => !chain.NativeCurrency.HasBalance),
            chain => Assert.True(chain.NativeCurrency is { WrappedTokenAddress: null, NativeTokenAddress: null }, chain.Name)
        );
}
