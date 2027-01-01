using EtherSharp.RPC.Transport;
using Farsight.Chains;
using Farsight.Rpc.Sdk.Evm;
using Farsight.Rpc.Types;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using static Farsight.Rpc.Sdk.Client.IFarsightRpcClient;

namespace Farsight.Rpc.Sdk.Client;

public sealed class FarsightRpcClient : IFarsightRpcClient, IDisposable
{
    private static readonly TimeSpan _evmEndpointCooldown = TimeSpan.FromSeconds(30);

    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly HttpClient? _httpClient;
    private readonly EvmRpcResiliencyOptions _resiliencyOptions;

    // Loaded once per API key and shared by all of its EVM transports
    private readonly Lock _evmRpcsLock = new Lock();
    private readonly Dictionary<string, Task<ApiKeyEvmRpcs>> _evmRpcs = [];
    private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
    private bool _isDisposed;

    internal FarsightRpcClient(IHttpClientFactory httpClientFactory, FarsightRpcOptions options)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);
        _httpClientFactory = httpClientFactory;
        _resiliencyOptions = options.EvmResiliency;
    }

    public FarsightRpcClient(FarsightRpcOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _httpClient = new HttpClient();
        _resiliencyOptions = options.EvmResiliency;
        ConfigureClient(_httpClient, options);
    }

    public async Task<GetEvmRpcsResult> GetEvmRpcsAsync(
        string apiKey, EntityTagHeaderValue? ifNoneMatch = null, CancellationToken cancellationToken = default
    )
    {
        using var request = CreateRpcRequest("/api/Rpcs", apiKey, ifNoneMatch);
        using var response = await CreateClient().SendAsync(request, cancellationToken);

        switch(response.StatusCode)
        {
            case HttpStatusCode.NotModified when ifNoneMatch is not null:
                return GetEvmRpcsResult.NotModified.Instance;
            case HttpStatusCode.Forbidden:
                return GetEvmRpcsResult.InvalidApiKey.Instance;
            case HttpStatusCode.OK:
                var result = await response.Content.ReadFromJsonAsync(FarsightRpcJsonContext.Default.ApiKeyEvmRpcsDto, cancellationToken)
                    ?? throw new InvalidOperationException("Null response");
                var resolveProvider = (Guid providerId) => result.Providers.FirstOrDefault(x => x.Id == providerId)
                    ?? throw new InvalidOperationException($"RPC response referenced unknown provider '{providerId}'.");

                var rpcs = result.Rpcs.ToDictionary(
                    group => EvmChainRegistry.Chains.FirstOrDefault(x => x.Name == group.Key)
                        ?? throw new InvalidOperationException($"RPC response referenced unknown chain '{group.Key}'."),
                    group => group.Value.Select(rpc => new EvmRpcEndpoint
                    {
                        Id = rpc.Id,
                        Address = rpc.Address,
                        Provider = resolveProvider(rpc.ProviderId),
                        Capabilities = rpc.Capabilities,
                        EthGetLogsLimit = rpc.EthGetLogsLimit,
                        Order = rpc.Order,
                        Tags = rpc.Tags,
                    }).ToImmutableArray()
                );
                PublicRpcsState publicRpcs = result.PublicRpcsStatus switch
                {
                    PublicRpcsStatus.Disabled => PublicRpcsState.Disabled.Instance,
                    PublicRpcsStatus.NotReady => PublicRpcsState.NotReady.Instance,
                    PublicRpcsStatus.Ready => new PublicRpcsState.Ready(
                        result.PublicRpcs.ToDictionary(
                            group => EvmChainRegistry.Chains.FirstOrDefault(x => x.Name == group.Key)
                                ?? throw new InvalidOperationException($"RPC response referenced unknown chain '{group.Key}'."),
                            group => group.Value
                        ),
                        result.PublicRpcsUpdatedAt
                            ?? throw new InvalidOperationException("RPC response reported ready public RPCs without an update timestamp.")
                    ),
                    _ => throw new InvalidOperationException($"RPC response reported unknown public RPC status '{result.PublicRpcsStatus}'.")
                };

                return new GetEvmRpcsResult.Success(rpcs, publicRpcs, result.Providers, result.ErrorGroups, response.Headers.ETag);
            default:
                response.EnsureSuccessStatusCode();
                throw new InvalidOperationException();
        }
    }

    public async Task<GetSvmRpcsResult> GetSvmRpcsAsync(
        string apiKey, EntityTagHeaderValue? ifNoneMatch = null, CancellationToken cancellationToken = default
    )
    {
        using var request = CreateRpcRequest("/api/Rpcs/Svm", apiKey, ifNoneMatch);
        using var response = await CreateClient().SendAsync(request, cancellationToken);

        switch(response.StatusCode)
        {
            case HttpStatusCode.NotModified when ifNoneMatch is not null:
                return GetSvmRpcsResult.NotModified.Instance;
            case HttpStatusCode.Forbidden:
                return GetSvmRpcsResult.InvalidApiKey.Instance;
            case HttpStatusCode.OK:
                var result = await response.Content.ReadFromJsonAsync(FarsightRpcJsonContext.Default.ApiKeySvmRpcsDto, cancellationToken)
                    ?? throw new InvalidOperationException("Null response");

                var rpcs = result.Rpcs.ToDictionary(
                    group => SvmChainRegistry.Chains.FirstOrDefault(x => x.Name == group.Key)
                        ?? throw new InvalidOperationException($"RPC response referenced unknown SVM chain '{group.Key}'."),
                    group => group.Value.Select(rpc => new SvmRpcEndpoint
                    {
                        Id = rpc.Id,
                        Address = rpc.Address,
                        Provider = result.Providers.FirstOrDefault(x => x.Id == rpc.ProviderId)
                            ?? throw new InvalidOperationException($"RPC response referenced unknown provider '{rpc.ProviderId}'."),
                        Order = rpc.Order,
                    }).ToImmutableArray()
                );

                return new GetSvmRpcsResult.Success(rpcs, result.Providers, response.Headers.ETag);
            default:
                response.EnsureSuccessStatusCode();
                throw new InvalidOperationException();
        }
    }

    public async Task<GetWalletInfoResult> GetWalletInfoAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/Wallets/Info");
        request.Headers.Add(ApiKeyHeaders.API_KEY, apiKey);
        using var response = await CreateClient().SendAsync(request, cancellationToken);

        switch(response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return GetWalletInfoResult.InvalidApiKey.Instance;
            case HttpStatusCode.OK:
                var result = await response.Content.ReadFromJsonAsync(FarsightRpcJsonContext.Default.WalletInfoDto, cancellationToken)
                    ?? throw new InvalidOperationException("Null response");
                return new GetWalletInfoResult.Success(result.Address);
            default:
                response.EnsureSuccessStatusCode();
                throw new InvalidOperationException();
        }
    }

    public async Task<SignResult> SignAsync(string apiKey, byte[] data, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentNullException.ThrowIfNull(data);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/Wallets/Sign")
        {
            Content = JsonContent.Create(
                new WalletSignRequestDto(data),
                FarsightRpcJsonContext.Default.WalletSignRequestDto
            ),
        };
        request.Headers.Add(ApiKeyHeaders.API_KEY, apiKey);
        using var response = await CreateClient().SendAsync(request, cancellationToken);

        switch(response.StatusCode)
        {
            case HttpStatusCode.BadRequest:
                return SignResult.InvalidData.Instance;
            case HttpStatusCode.Forbidden:
                return SignResult.InvalidApiKey.Instance;
            case HttpStatusCode.OK:
                var result = await response.Content.ReadFromJsonAsync(FarsightRpcJsonContext.Default.WalletSignResponseDto, cancellationToken)
                    ?? throw new InvalidOperationException("Null response");
                return new SignResult.Success(result.Signature);
            default:
                response.EnsureSuccessStatusCode();
                throw new InvalidOperationException();
        }
    }

    public IRPCTransport CreateEvmTransport(
        string apiKey, EvmChainMetadata chain, string tag, IServiceProvider serviceProvider, int? maxConcurrentRequests = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        if(maxConcurrentRequests is int maxConcurrency)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency, nameof(maxConcurrentRequests));
        }

        return new FallbackEvmRpcTransport(
            async ct => (await GetCachedEvmRpcsAsync(apiKey, ct)).CreateEndpoints(chain, tag, _resiliencyOptions, serviceProvider),
            _resiliencyOptions.RequestTimeout,
            _evmEndpointCooldown,
            chain.Name,
            tag,
            maxConcurrentRequests,
            serviceProvider.GetService<ILoggerFactory>()
        );
    }

    public IRPCTransport CreateEvmTransport(
        string apiKey, EvmChainMetadata chain, IServiceProvider serviceProvider, Action<EvmRpcTransportBuilder> configure
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(configure);

        var builder = new EvmRpcTransportBuilder((tag, maxConcurrentRequests) => CreateEvmTransport(
            apiKey, chain, tag, serviceProvider, maxConcurrentRequests
        ));
        configure(builder);
        return builder.Build();
    }

    public void Dispose()
    {
        lock(_evmRpcsLock)
        {
            if(_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            foreach(var load in _evmRpcs.Values)
            {
                _ = load.ContinueWith(
                    static load => load.Result.Dispose(),
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnRanToCompletion,
                    TaskScheduler.Default
                );
            }
        }

        _disposeCts.Cancel();
        _httpClient?.Dispose();
    }

    private async Task<ApiKeyEvmRpcs> GetCachedEvmRpcsAsync(string apiKey, CancellationToken cancellationToken)
    {
        Task<ApiKeyEvmRpcs>? load;
        lock(_evmRpcsLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if(!_evmRpcs.TryGetValue(apiKey, out load))
            {
                load = LoadEvmRpcsAsync(apiKey);
                _evmRpcs.Add(apiKey, load);
            }
        }

        try
        {
            return await load.WaitAsync(cancellationToken);
        }
        catch when(load.IsFaulted || load.IsCanceled)
        {
            // A failed load is dropped, so the next transport of the API key retries it
            lock(_evmRpcsLock)
            {
                if(_evmRpcs.TryGetValue(apiKey, out var current) && current == load)
                {
                    _ = _evmRpcs.Remove(apiKey);
                }
            }

            throw;
        }
    }

    private async Task<ApiKeyEvmRpcs> LoadEvmRpcsAsync(string apiKey)
    {
        var result = await GetEvmRpcsAsync(apiKey, cancellationToken: _disposeCts.Token);
        return result switch
        {
            GetEvmRpcsResult.Success success => new ApiKeyEvmRpcs(success),
            GetEvmRpcsResult.NotModified => throw new UnreachableException("The initial lookup sends no ETag."),
            GetEvmRpcsResult.InvalidApiKey => throw new InvalidOperationException("The Farsight RPC API key was rejected."),
        };
    }

    private static HttpRequestMessage CreateRpcRequest(string path, string apiKey, EntityTagHeaderValue? ifNoneMatch)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(ApiKeyHeaders.API_KEY, apiKey);
        if(ifNoneMatch is not null)
        {
            request.Headers.IfNoneMatch.Add(ifNoneMatch);
        }

        return request;
    }

    private HttpClient CreateClient()
        => _httpClientFactory?.CreateClient(DependencyInjection.HTTP_CLIENT_NAME) ?? _httpClient!;

    internal static void ConfigureClient(HttpClient client, FarsightRpcOptions options)
        => client.BaseAddress = options.ApiUrl;
}
