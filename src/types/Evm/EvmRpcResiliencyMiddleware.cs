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

    private readonly string _chainName;
    private readonly ILogger? _logger;
    private readonly Counter<long>? _retryCounter;
    private readonly Counter<long>? _overwhelmedCounter;
    private readonly EvmRpcResiliencyOptions _options;
    private readonly EvmRpcErrorClassifier _classifier;

    private readonly TagList _retryTags;
    private readonly TagList _overwhelmedSoftTags;
    private readonly TagList _overwhelmedHardTags;
    private readonly TagList _overwhelmedTimeoutTags;

    public EvmRpcResiliencyMiddleware(
        string chainName,
        IEnumerable<RpcErrorGroupDto> errorGroups,
        EvmRpcResiliencyOptions? options = null,
        ILoggerFactory? loggerFactory = null,
        IMeterFactory? meterFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chainName);

        _chainName = chainName;
        _options = options ?? new EvmRpcResiliencyOptions();
        _classifier = new EvmRpcErrorClassifier(errorGroups);
        _logger = loggerFactory?.CreateLogger<EvmRpcResiliencyMiddleware>();

        var meter = meterFactory?.Create(METER_NAME);
        _retryCounter = meter?.CreateCounter<long>(RETRY_COUNTER_NAME);
        _overwhelmedCounter = meter?.CreateCounter<long>(OVERWHELMED_COUNTER_NAME);

        _retryTags = new() { { "chain", chainName } };
        _overwhelmedSoftTags = new() { { "chain", chainName }, { "kind", "soft" } };
        _overwhelmedHardTags = new() { { "chain", chainName }, { "kind", "hard" } };
        _overwhelmedTimeoutTags = new() { { "chain", chainName }, { "kind", "timeout" } };

        _retryCounter?.Add(0, _retryTags);
        _overwhelmedCounter?.Add(0, _overwhelmedSoftTags);
        _overwhelmedCounter?.Add(0, _overwhelmedHardTags);
        _overwhelmedCounter?.Add(0, _overwhelmedTimeoutTags);
    }

    public async Task<RpcResult<TResult>> HandleAsync<TResult>(
        RpcRequestContext context,
        Func<CancellationToken, Task<RpcResult<TResult>>> onNext,
        CancellationToken cancellationToken
    )
    {
        long startTimestamp = Stopwatch.GetTimestamp();
        int softOverwhelmedRetries = 0;
        int timeoutRetries = 0;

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
                    failure = new RpcFailure(RpcFailureKind.Timeout, $"No response within {_options.RequestTimeout.TotalSeconds:0.###}s");
                }
                catch(Exception ex) when(_classifier.Classify(ex) is { } exceptionFailure)
                {
                    failure = exceptionFailure;
                }
            }

            bool shouldRetry = retryAttempt < _options.MaxRetryAttempts && failure.Kind switch
            {
                RpcFailureKind.Transient => true,
                RpcFailureKind.SoftOverwhelmed => softOverwhelmedRetries < _options.MaxSoftOverwhelmedRetries,
                RpcFailureKind.Timeout => timeoutRetries < _options.MaxTimeoutRetries,
                RpcFailureKind.HardOverwhelmed => false,
                _ => throw new UnreachableException()
            };

            if(!shouldRetry)
            {
                throw CreateFailureException(context.Method, failure, retryAttempt + 1, Stopwatch.GetElapsedTime(startTimestamp));
            }

            var retryDelay = GetRetryDelay(retryAttempt, failure.Kind);
            _logger?.Resiliency.RetryingRequest(context.Method, _chainName, retryDelay.TotalSeconds, retryAttempt + 1, failure.Kind, failure.Reason);
            _retryCounter?.Add(1, _retryTags);

            if(failure.Kind == RpcFailureKind.SoftOverwhelmed)
            {
                softOverwhelmedRetries++;
                _overwhelmedCounter?.Add(1, _overwhelmedSoftTags);
            }
            else if(failure.Kind == RpcFailureKind.Timeout)
            {
                timeoutRetries++;
            }

            await Task.Delay(retryDelay, cancellationToken);
        }
    }

    private TimeSpan GetRetryDelay(int retryAttempt, RpcFailureKind kind)
    {
        double exponentialTicks = Math.Min(_options.RetryDelay.Ticks * Math.Pow(2, retryAttempt), _options.MaxRetryDelay.Ticks);
        // Uniform jitter in [0.5, 1.5) keeps the median at the exponential delay while spreading concurrent retries.
        double jitteredTicks = Math.Min(exponentialTicks * (0.5 + Random.Shared.NextDouble()), _options.MaxRetryDelay.Ticks);

        return TimeSpan.FromTicks((long) (kind == RpcFailureKind.SoftOverwhelmed
            ? jitteredTicks * SOFT_OVERWHELMED_DELAY_MULTIPLIER
            : jitteredTicks));
    }

    private RpcRequestFailedException CreateFailureException(string method, RpcFailure failure, int attempts, TimeSpan elapsed)
    {
        _logger?.Resiliency.GivingUp(method, _chainName, attempts, elapsed.TotalSeconds, failure.Kind, failure.Reason);

        switch(failure.Kind)
        {
            case RpcFailureKind.Transient:
                return new RpcRetriesExhaustedException(_chainName, method, attempts, elapsed, failure.Reason);
            case RpcFailureKind.Timeout:
                _overwhelmedCounter?.Add(1, _overwhelmedTimeoutTags);
                return new RpcOverwhelmedException.Timeout(_chainName, method, attempts, elapsed, failure.Reason);
            case RpcFailureKind.SoftOverwhelmed:
            case RpcFailureKind.HardOverwhelmed:
                _overwhelmedCounter?.Add(1, _overwhelmedHardTags);
                return new RpcOverwhelmedException.Rejected(_chainName, method, attempts, elapsed, failure.Reason);
            default:
                throw new UnreachableException();
        }
    }
}
