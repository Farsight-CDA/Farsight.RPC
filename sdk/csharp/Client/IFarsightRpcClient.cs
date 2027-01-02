using EtherSharp.RPC.Transport;
using Farsight.Chains;
using Farsight.Rpc.Sdk.Evm;
using Farsight.Rpc.Types;
using System.Collections.Immutable;
using System.Net.Http.Headers;

namespace Farsight.Rpc.Sdk.Client;

public partial interface IFarsightRpcClient
{
    /// <summary>
    /// Represents the possible outcomes of an EVM RPC lookup request.
    /// </summary>
    public closed record GetEvmRpcsResult
    {
        /// <summary>
        /// Represents a successful EVM RPC lookup.
        /// </summary>
        /// <param name="Rpcs">The EVM RPC endpoints available to the provided API key, grouped by chain metadata.</param>
        /// <param name="PublicRpcs">
        /// The public RPC endpoints available to the provided API key.
        /// <see cref="PublicRpcsState.NotReady"/> means the server is still validating public RPCs after startup.
        /// <paramref name="Rpcs"/> can be used immediately; call <see cref="GetEvmRpcsAsync"/> again later to get the public endpoints.
        /// </param>
        /// <param name="Providers">The providers referenced by the returned RPC endpoints.</param>
        /// <param name="ErrorGroups">The globally configured RPC error groups.</param>
        /// <param name="ETag">The server's validator for this configuration, if available.</param>
        public sealed record Success(
            Dictionary<EvmChainMetadata, ImmutableArray<EvmRpcEndpoint>> Rpcs,
            PublicRpcsState PublicRpcs,
            ImmutableArray<RpcProviderDto> Providers,
            ImmutableArray<RpcErrorGroupDto> ErrorGroups,
            EntityTagHeaderValue? ETag = null
        ) : GetEvmRpcsResult;

        /// <summary>
        /// The supplied ETag matched the current EVM configuration (HTTP 304).
        /// </summary>
        public sealed record NotModified : GetEvmRpcsResult
        {
            internal static NotModified Instance { get; } = new();
        }

        /// <summary>
        /// Represents a response where the provided API key was not found.
        /// </summary>
        public sealed record InvalidApiKey : GetEvmRpcsResult
        {
            internal static InvalidApiKey Instance { get; } = new();
        }
    }

    /// <summary>
    /// Represents the availability of public RPC endpoints for an API key.
    /// </summary>
    public closed record PublicRpcsState
    {
        /// <summary>
        /// Represents an environment that has public RPCs disabled, or a server that does not probe public RPCs.
        /// </summary>
        public sealed record Disabled : PublicRpcsState
        {
            internal static Disabled Instance { get; } = new();
        }

        /// <summary>
        /// Represents a server that has not completed its first public RPC validation yet.
        /// This is transient; retry the request later to get the public endpoints.
        /// </summary>
        public sealed record NotReady : PublicRpcsState
        {
            internal static NotReady Instance { get; } = new();
        }

        /// <summary>
        /// Represents validated public RPC endpoints.
        /// </summary>
        /// <param name="Rpcs">The validated public RPC endpoints, grouped by chain metadata. Chains without working public endpoints are omitted.</param>
        /// <param name="UpdatedAt">The timestamp of the last successful public RPC registry refresh.</param>
        public sealed record Ready(
            Dictionary<EvmChainMetadata, ImmutableArray<Uri>> Rpcs,
            DateTimeOffset UpdatedAt
        ) : PublicRpcsState;
    }

    /// <summary>
    /// Represents the possible outcomes of an SVM RPC lookup request.
    /// </summary>
    public closed record GetSvmRpcsResult
    {
        /// <summary>
        /// Represents a successful SVM RPC lookup.
        /// </summary>
        /// <param name="Rpcs">The SVM RPC endpoints available to the provided API key in priority order, grouped by chain metadata. Chains without endpoints are omitted.</param>
        /// <param name="Providers">The providers referenced by the returned RPC endpoints.</param>
        /// <param name="ETag">The server's validator for this configuration, if available.</param>
        public sealed record Success(
            Dictionary<SvmChainMetadata, ImmutableArray<SvmRpcEndpoint>> Rpcs,
            ImmutableArray<RpcProviderDto> Providers,
            EntityTagHeaderValue? ETag = null
        ) : GetSvmRpcsResult;

        /// <summary>
        /// The supplied ETag matched the current SVM configuration (HTTP 304).
        /// </summary>
        public sealed record NotModified : GetSvmRpcsResult
        {
            internal static NotModified Instance { get; } = new();
        }

        /// <summary>
        /// Represents a response where the provided API key was not found.
        /// </summary>
        public sealed record InvalidApiKey : GetSvmRpcsResult
        {
            internal static InvalidApiKey Instance { get; } = new();
        }
    }

    /// <summary>
    /// Represents the possible outcomes of a wallet information request.
    /// </summary>
    public closed record GetWalletInfoResult
    {
        /// <summary>
        /// Represents a successful wallet information request.
        /// </summary>
        /// <param name="Address">The address associated with the wallet API key.</param>
        public sealed record Success(string Address) : GetWalletInfoResult;

        /// <summary>
        /// Represents a response where the provided wallet API key was not found.
        /// </summary>
        public sealed record InvalidApiKey : GetWalletInfoResult
        {
            internal static InvalidApiKey Instance { get; } = new();
        }
    }

    /// <summary>
    /// Represents the possible outcomes of a wallet signing request.
    /// </summary>
    public closed record SignResult
    {
        /// <summary>
        /// Represents a successful signing request.
        /// </summary>
        /// <param name="Signature">
        /// The signature produced by the wallet private key.
        /// Secp256k1: 65 bytes, <c>r || s || v</c> with <c>r</c> and <c>s</c> as 32-byte big-endian scalars and <c>v</c> the recovery id.
        /// Ed25519: the 64-byte RFC 8032 signature.
        /// </param>
        public sealed record Success(byte[] Signature) : SignResult;

        /// <summary>
        /// Represents a response where the provided wallet API key was not found.
        /// </summary>
        public sealed record InvalidApiKey : SignResult
        {
            internal static InvalidApiKey Instance { get; } = new();
        }

        /// <summary>
        /// Represents a response where the data is invalid for the wallet private key's curve.
        /// </summary>
        public sealed record InvalidData : SignResult
        {
            internal static InvalidData Instance { get; } = new();
        }
    }

    /// <summary>
    /// Gets the EVM RPC endpoints available to the provided API key.
    /// </summary>
    /// <param name="apiKey">The API key used to authorize the request.</param>
    /// <param name="ifNoneMatch">The ETag from a previous EVM lookup for this API key, or null for a full response.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The EVM lookup result, including <see cref="GetEvmRpcsResult.NotModified"/> if the ETag matches.</returns>
    public Task<GetEvmRpcsResult> GetEvmRpcsAsync(
        string apiKey, EntityTagHeaderValue? ifNoneMatch = null, CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Gets the SVM RPC endpoints available to the provided API key.
    /// </summary>
    /// <param name="apiKey">The API key used to authorize the request.</param>
    /// <param name="ifNoneMatch">The ETag from a previous SVM lookup for this API key, or null for a full response.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The SVM lookup result, including <see cref="GetSvmRpcsResult.NotModified"/> if the ETag matches.</returns>
    public Task<GetSvmRpcsResult> GetSvmRpcsAsync(
        string apiKey, EntityTagHeaderValue? ifNoneMatch = null, CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Gets information about the wallet private key associated with a wallet API key.
    /// </summary>
    /// <param name="apiKey">The wallet API key used to authorize the request.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The linked key information or the reason the request was rejected.</returns>
    public Task<GetWalletInfoResult> GetWalletInfoAsync(string apiKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Signs data with the wallet private key associated with the provided wallet API key.
    /// </summary>
    /// <param name="apiKey">The wallet API key used to authorize the request.</param>
    /// <param name="data">The raw data to sign. Secp256k1 keys require exactly 32 bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The signature or the reason the request was rejected.</returns>
    public Task<SignResult> SignAsync(string apiKey, byte[] data, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an EtherSharp transport for the RPC endpoints of a chain that carry the provided tag.
    /// Initialization waits for the first ready endpoint. The others connect in the background.
    /// </summary>
    /// <param name="apiKey">The API key used to authorize the request.</param>
    /// <param name="chain">The chain whose RPC endpoints the transport uses.</param>
    /// <param name="tag">The tag that selects the RPC endpoints.</param>
    /// <param name="serviceProvider">The service provider of the EtherSharp client the transport is registered with.</param>
    /// <param name="maxConcurrentRequests">The maximum number of requests the transport sends at once, or <see langword="null"/> for no limit.</param>
    /// <returns>A transport that retries failed requests on the next RPC endpoint, using <see cref="FarsightRpcOptions.EvmResiliency"/>.</returns>
    public IRPCTransport CreateEvmTransport(
        string apiKey, EvmChainMetadata chain, string tag, IServiceProvider serviceProvider, int? maxConcurrentRequests = null
    );

    /// <summary>
    /// Creates an EtherSharp transport configured across one or more RPC tags of a chain.
    /// </summary>
    /// <param name="apiKey">The API key used to authorize the request.</param>
    /// <param name="chain">The chain whose RPC endpoints the transport uses.</param>
    /// <param name="serviceProvider">The service provider of the EtherSharp client the transport is registered with.</param>
    /// <param name="configure">Configures the transport tags, optional subscriptions tag, and request routing.</param>
    /// <returns>A transport that routes requests across transports created by <see cref="CreateEvmTransport(String, EvmChainMetadata, String, IServiceProvider, Int32?)"/>.</returns>
    public IRPCTransport CreateEvmTransport(
        string apiKey, EvmChainMetadata chain, IServiceProvider serviceProvider, Action<EvmRpcTransportBuilder> configure
    );
}
