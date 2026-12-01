using EtherSharp.Common;
using EtherSharp.RPC;
using Farsight.Rpc.Types.Common.Extensions;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Farsight.Rpc.Types.Evm;

public sealed class EvmRpcResiliencyMiddleware : IRpcMiddleware
{
    private const string METER_NAME = Diagnostics.METER_NAME;
    private const string RETRY_COUNTER_NAME = "ethersharp.rpc.retries";
    private const string OVERWHELMED_COUNTER_NAME = "ethersharp.rpc.overwhelmed";
    private const double SOFT_OVERWHELMED_DELAY_MULTIPLIER = 4;

    private readonly ILogger? _logger;
    private readonly Counter<long>? _retryCounter;
    private readonly Counter<long>? _overwhelmedCounter;
    private readonly EvmRpcResiliencyOptions _options;
    private readonly EvmRpcErrorClassifier _classifier;
    private readonly string _timeoutReason;

    private readonly TagList _retryTags;
    private readonly TagList _overwhelmedSoftTags;
    private readonly TagList _overwhelmedHardTags;

    public EvmRpcResiliencyMiddleware(
        string chainName,
        IEnumerable<RpcErrorGroupDto> errorGroups,
        EvmRpcResiliencyOptions? options = null,
        ILoggerFactory? loggerFactory = null,
        IMeterFactory? meterFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chainName);

        _options = options ?? new EvmRpcResiliencyOptions();
        _classifier = new EvmRpcErrorClassifier(errorGroups);
        _timeoutReason = $"Request aborted after {_options.RequestTimeout.TotalSeconds:0}s timeout";
        _logger = loggerFactory?.CreateLogger<EvmRpcResiliencyMiddleware>();

        var meter = meterFactory?.Create(METER_NAME);
        _retryCounter = meter?.CreateCounter<long>(RETRY_COUNTER_NAME);
        _overwhelmedCounter = meter?.CreateCounter<long>(OVERWHELMED_COUNTER_NAME);

        _retryTags = new() { { "chain", chainName } };
        _overwhelmedSoftTags = new() { { "chain", chainName }, { "kind", "soft" } };
        _overwhelmedHardTags = new() { { "chain", chainName }, { "kind", "hard" } };

        _retryCounter?.Add(0, _retryTags);
        _overwhelmedCounter?.Add(0, _overwhelmedSoftTags);
        _overwhelmedCounter?.Add(0, _overwhelmedHardTags);
    }

    public async Task<RpcResult<TResult>> HandleAsync<TResult>(
        RpcRequestContext context,
        Func<CancellationToken, Task<RpcResult<TResult>>> onNext,
        CancellationToken cancellationToken
    )
    {
        int softOverwhelmedRetries = 0;

        for(int retryAttempt = 0; ; retryAttempt++)
        {
            RpcFailure failure;

            // Disposed before the backoff so the attempt timeout does not outlive the attempt.
            using(var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                attemptCts.CancelAfter(_options.RequestTimeout);

                try
                {
                    var result = await onNext(attemptCts.Token);
                    if(_classifier.Classify(result) is not { } resultFailure)
                    {
                        return result;
                    }

                    failure = resultFailure;
                }
                catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested)
                {
                    failure = new RpcFailure(RpcErrorAction.SoftOverwhelmed, _timeoutReason);
                }
                catch(Exception ex) when(_classifier.Classify(ex) is { } exceptionFailure)
                {
                    failure = exceptionFailure;
                }
            }

            bool shouldRetry = retryAttempt < _options.MaxRetryAttempts && failure.Action switch
            {
                RpcErrorAction.Transient => true,
                RpcErrorAction.SoftOverwhelmed => softOverwhelmedRetries < _options.MaxSoftOverwhelmedRetries,
                RpcErrorAction.HardOverwhelmed => false,
                _ => throw new UnreachableException()
            };

            if(!shouldRetry)
            {
                throw failure.Action == RpcErrorAction.Transient
                    ? new RpcRetriesExhaustedException(failure.Reason)
                    : CreateOverwhelmedException(failure.Reason);
            }

            var retryDelay = GetRetryDelay(retryAttempt, failure.Action);
            _logger?.Resiliency.RetryingRequest(retryDelay, failure.Reason);
            _retryCounter?.Add(1, _retryTags);

            if(failure.Action == RpcErrorAction.SoftOverwhelmed)
            {
                softOverwhelmedRetries++;
                _overwhelmedCounter?.Add(1, _overwhelmedSoftTags);
            }

            await Task.Delay(retryDelay, cancellationToken);
        }
    }

    private TimeSpan GetRetryDelay(int retryAttempt, RpcErrorAction action)
    {
        double exponentialTicks = Math.Min(_options.RetryDelay.Ticks * Math.Pow(2, retryAttempt), _options.MaxRetryDelay.Ticks);
        // Uniform jitter in [0.5, 1.5) keeps the median at the exponential delay while spreading concurrent retries.
        double jitteredTicks = Math.Min(exponentialTicks * (0.5 + Random.Shared.NextDouble()), _options.MaxRetryDelay.Ticks);

        return TimeSpan.FromTicks((long) (action == RpcErrorAction.SoftOverwhelmed
            ? jitteredTicks * SOFT_OVERWHELMED_DELAY_MULTIPLIER
            : jitteredTicks));
    }

    private RpcOverwhelmedException CreateOverwhelmedException(string reason)
    {
        _logger?.Resiliency.EndpointOverwhelmed(reason);
        _overwhelmedCounter?.Add(1, _overwhelmedHardTags);
        return new RpcOverwhelmedException(reason);
    }
}
