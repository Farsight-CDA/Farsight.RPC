# Farsight.Chains

Standalone chain metadata for Farsight applications. A .NET library that embeds JSON chain configuration files as resources and exposes them through a typed API.

## Usage

Add the NuGet package to your project:

```xml
<PackageReference Include="Farsight.Chains" Version="1.0.1" />
```

Retrieve the metadata of all EVM or SVM chains:

```csharp
using Farsight.Chains;

ImmutableArray<EvmChainMetadata> evmChains = EvmChainRegistry.Chains;
ImmutableArray<SvmChainMetadata> svmChains = SvmChainRegistry.Chains;
```

Each `EvmChainMetadata` record contains:

| Property | Type | Description |
|---|---|---|
| `Name` | `string` | Human-readable chain name |
| `Finality` | `FinalityType` | How quickly blocks become irreversible: `Slow` (minutes or L1-dependent), `Fast` (finalized within a few blocks, latest can still change) or `Instant` (latest is final) |
| `SupportsPriorityFees` | `bool` | Whether priority fees are supported |
| `SupportsGasRefunds` | `bool` | Whether gas refunds are supported |
| `TransactionGasLimit` | `ulong` | Highest gas limit a transaction can use. Chains without a dedicated limit use what fits into a block |
| `EthCallGasLimitM` | `ulong?` | Optional `eth_call` gas limit (in millions) for chains whose RPCs default to less gas than they accept |
| `NativeCurrency` | `NativeCurrency` | Native currency info (name, symbol, decimals, whether accounts can hold it, Pyth feed ID, wrapped and native-backed token addresses) |
| `FlashCallerAddress` | `Address` | Flash caller contract address |
| `StablecoinAddresses` | `ReadOnlyMemory<Address>` | Stablecoin contract addresses |
| `Api3` | `Api3Config?` | Optional API3 market contract address |
| `Pyth` | `PythConfig?` | Optional Pyth oracle contract address |

`SvmChainMetadata` only contains the `Name`.

## Supported SVM Chains

- Solana

## Supported EVM Chains

| Chain | Native Currency |
|---|---|
| Arbitrum | ETH |
| Arc | USDC |
| Avalanche C-Chain | AVAX |
| BSquared | BTC |
| Base | ETH |
| Berachain | BERA |
| BSC | BNB |
| Celo | CELO |
| CoreDAO | CORE |
| Citrea | cBTC |
| CronosEVM | CRO |
| Ethereum | ETH |
| Etherlink | XTZ |
| Flare | FLR |
| Flow | FLOW |
| Fraxtal | FRAX |
| Gnosis | xDAI |
| Hemi | ETH |
| HyperEVM | HYPE |
| Ink | ETH |
| Kaia | KAIA |
| Katana | ETH |
| Linea | ETH |
| Mantle | MNT |
| MegaETH | ETH |
| Monad | MON |
| Nibiru | NIBI |
| Optimism | ETH |
| Plasma | ETH |
| Plume | ETH |
| Polygon | POL |
| PulseChain | PLS |
| Rise Chain | ETH |
| Robinhood Chain | ETH |
| Rootstock | RBTC |
| Scroll | ETH |
| Sei | SEI |
| Sonic | S |
| Soneium | ETH |
| TAC | TAC |
| Tempo | USD |
| Unichain | ETH |
| Worldchain | ETH |

## Adding a New EVM Chain

1. Create a JSON file in the `chains/` directory matching the schema of existing entries.
2. The file is automatically embedded as a resource and included via the `../chains/*.json` glob in the project file.
3. Rebuild the project — `EvmChainRegistry.Chains` will pick it up automatically.
