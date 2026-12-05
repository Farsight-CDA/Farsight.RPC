using EtherSharp.RPC;
using Microsoft.Extensions.Logging;
using System.Diagnostics.Metrics;

namespace Farsight.Rpc.Types.Evm;

public sealed class EvmRpcResiliencyMiddleware : IRpcMiddleware
{
    private readonly EvmRpcResiliencyOptions _options;
    private readonly EvmRpcRetryPolicy _retryPolicy;

    public EvmRpcResiliencyMiddleware(
        string chainName,
        IEnumerable<RpcErrorGroupDto> errorGroups,
        EvmRpcResiliencyOptions? options = null,
        ILoggerFactory? loggerFactory = null,
        IMeterFactory? meterFactory = null)
    {
        _options = options ?? new EvmRpcResiliencyOptions();
        _retryPolicy = new EvmRpcRetryPolicy(
            chainName,
            new EvmRpcErrorClassifier(errorGroups),
            _options,
            loggerFactory?.CreateLogger<EvmRpcResiliencyMiddleware>(),
            meterFactory
        );
    }

    public Task<RpcResult<TResult>> HandleAsync<TResult>(
        RpcRequestContext context,
        Func<CancellationToken, Task<RpcResult<TResult>>> onNext,
        CancellationToken cancellationToken
    ) => _retryPolicy.ExecuteAsync(
        context.Method,
        async ct =>
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_options.RequestTimeout);
            return await onNext(timeoutCts.Token);
        },
        null,
        cancellationToken
    );
}
