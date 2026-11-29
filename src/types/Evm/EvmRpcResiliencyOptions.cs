namespace Farsight.Rpc.Types.Evm;

public sealed class EvmRpcResiliencyOptions
{
    public static EvmRpcResiliencyOptions Default => new();

    public int MaxRetryAttempts { get; }
    public int MaxSoftOverwhelmedRetries { get; }
    public TimeSpan RetryDelay { get; }
    public TimeSpan MaxRetryDelay { get; }
    public TimeSpan RequestTimeout { get; }

    public EvmRpcResiliencyOptions(
        int maxRetryAttempts = 20,
        int maxSoftOverwhelmedRetries = 4,
        TimeSpan? retryDelay = null,
        TimeSpan? maxRetryDelay = null,
        TimeSpan? requestTimeout = null)
    {
        retryDelay ??= TimeSpan.FromMilliseconds(150);
        maxRetryDelay ??= TimeSpan.FromSeconds(30);
        requestTimeout ??= TimeSpan.FromSeconds(60);

        ArgumentOutOfRangeException.ThrowIfNegative(maxRetryAttempts);
        ArgumentOutOfRangeException.ThrowIfNegative(maxSoftOverwhelmedRetries);
        ArgumentOutOfRangeException.ThrowIfLessThan(retryDelay.Value, TimeSpan.Zero, nameof(retryDelay));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRetryDelay.Value, TimeSpan.Zero, nameof(maxRetryDelay));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(requestTimeout.Value, TimeSpan.Zero, nameof(requestTimeout));

        MaxRetryAttempts = maxRetryAttempts;
        MaxSoftOverwhelmedRetries = maxSoftOverwhelmedRetries;
        RetryDelay = retryDelay.Value;
        MaxRetryDelay = maxRetryDelay.Value;
        RequestTimeout = requestTimeout.Value;
    }
}
