using EtherSharp.Common;
using EtherSharp.RPC;
using Farsight.Rpc.Types.Common.Extensions;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Retries RPC requests whose failures the classifier marks as retryable, with exponential backoff and jitter.
/// Callers cancel each attempt after <see cref="EvmRpcResiliencyOptions.RequestTimeout"/>, so they decide when the timeout starts.
/// </summary>
public sealed class EvmRpcRetryPolicy
{
    private const string RETRY_COUNTER_NAME = "ethersharp.rpc.retries";
    private const string FAILURE_COUNTER_NAME = "ethersharp.rpc.failures";
    private const double SOFT_OVERWHELMED_DELAY_MULTIPLIER = 4;

    private readonly string _chainName;
    private readonly EvmRpcErrorClassifier _classifier;
    private readonly EvmRpcResiliencyOptions _options;
    private readonly ILogger? _logger;
    private readonly Counter<long>? _retryCounter;
    private readonly Counter<long>? _failureCounter;

    public EvmRpcRetryPolicy(
        string chainName,
        EvmRpcErrorClassifier classifier,
        EvmRpcResiliencyOptions options,
        ILogger? logger,
        IMeterFactory? meterFactory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chainName);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(options);

        _chainName = chainName;
        _classifier = classifier;
        _options = options;
        _logger = logger;

        var meter = meterFactory?.Create(Diagnostics.METER_NAME);
        _retryCounter = meter?.CreateCounter<long>(RETRY_COUNTER_NAME);
        _failureCounter = meter?.CreateCounter<long>(FAILURE_COUNTER_NAME);
    }

    /// <summary>
    /// Runs <paramref name="attempt"/> until it succeeds, fails with an error that should be passed to the caller, or runs out of retries.
    /// </summary>
    /// <param name="onFailure">Called with every classified failure before it is retried or thrown.</param>
    public async Task<RpcResult<TResult>> ExecuteAsync<TResult>(
        string method,
        Func<CancellationToken, Task<RpcResult<TResult>>> attempt,
        Action<RpcFailure>? onFailure,
        CancellationToken cancellationToken
    )
    {
        long startTimestamp = Stopwatch.GetTimestamp();
        int softOverwhelmedRetries = 0;
        int timeoutRetries = 0;

        for(int retryAttempt = 0; ; retryAttempt++)
        {
            RpcFailure failure;

            try
            {
                var result = await attempt(cancellationToken);
                if(result is not RpcResult<TResult>.Error error
                    || _classifier.Classify(error) is not { } resultFailure)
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

            onFailure?.Invoke(failure);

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
                throw CreateFailureException(method, failure, retryAttempt + 1, Stopwatch.GetElapsedTime(startTimestamp));
            }

            var retryDelay = GetRetryDelay(retryAttempt, failure.Kind);
            _logger?.Resiliency.RetryingRequest(method, _chainName, retryDelay.TotalSeconds, retryAttempt + 1, failure.Kind, failure.Reason);
            _retryCounter?.Add(1, CreateTags(method, failure.Kind));

            if(failure.Kind == RpcFailureKind.SoftOverwhelmed)
            {
                softOverwhelmedRetries++;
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
        _failureCounter?.Add(1, CreateTags(method, failure.Kind));

        return failure.Kind switch
        {
            RpcFailureKind.Transient => new RpcRetriesExhaustedException(_chainName, method, attempts, elapsed, failure.Reason),
            RpcFailureKind.Timeout => new RpcOverwhelmedException.Timeout(_chainName, method, attempts, elapsed, failure.Reason),
            RpcFailureKind.SoftOverwhelmed or RpcFailureKind.HardOverwhelmed
                => new RpcOverwhelmedException.Rejected(_chainName, method, attempts, elapsed, failure.Reason),
            _ => throw new UnreachableException()
        };
    }

    private TagList CreateTags(string method, RpcFailureKind kind)
        => new()
        {
            { "chain", _chainName },
            { "method", method },
            { "kind", GetKindTag(kind) }
        };

    private static string GetKindTag(RpcFailureKind kind)
        => kind switch
        {
            RpcFailureKind.Transient => "transient",
            RpcFailureKind.SoftOverwhelmed => "soft_overwhelmed",
            RpcFailureKind.HardOverwhelmed => "hard_overwhelmed",
            RpcFailureKind.Timeout => "timeout",
            _ => throw new UnreachableException()
        };
}
