using EtherSharp.RPC;
using System.Buffers;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Classifies RPC error responses and exceptions into retryable failures using the configured RPC error groups.
/// </summary>
public sealed class EvmRpcErrorClassifier
{
    private readonly SearchValues<string> _transientMessages;
    private readonly SearchValues<string> _softOverwhelmedMessages;
    private readonly SearchValues<string> _hardOverwhelmedMessages;

    public EvmRpcErrorClassifier(IEnumerable<RpcErrorGroupDto> errorGroups)
    {
        ArgumentNullException.ThrowIfNull(errorGroups);

        _transientMessages = SearchValues.Create(
            [.. errorGroups.Where(static group => group.Action == RpcErrorAction.Transient).SelectMany(static group => group.Errors)],
            StringComparison.OrdinalIgnoreCase
        );
        _softOverwhelmedMessages = SearchValues.Create(
            [.. errorGroups.Where(static group => group.Action == RpcErrorAction.SoftOverwhelmed).SelectMany(static group => group.Errors)],
            StringComparison.OrdinalIgnoreCase
        );
        _hardOverwhelmedMessages = SearchValues.Create(
            [.. errorGroups.Where(static group => group.Action == RpcErrorAction.HardOverwhelmed).SelectMany(static group => group.Errors)],
            StringComparison.OrdinalIgnoreCase
        );
    }

    /// <summary>
    /// Classifies an RPC result. Returns <see langword="null"/> for results that should be passed to the caller.
    /// </summary>
    public RpcFailure? Classify<TResult>(RpcResult<TResult> result)
        => result is RpcResult<TResult>.Error error
            ? Classify(error.Message)
            : null;

    /// <summary>
    /// Classifies an exception thrown while sending an RPC request, including its inner exceptions.
    /// Returns <see langword="null"/> for exceptions that should be passed to the caller.
    /// </summary>
    public RpcFailure? Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for(var current = exception; current is not null; current = current.InnerException)
        {
            if(Classify(current.Message) is { } failure)
            {
                return failure;
            }

            if(current is TimeoutException)
            {
                return new RpcFailure(RpcFailureKind.Timeout, current.Message);
            }

            if(current is HttpRequestException or IOException or SocketException or WebSocketException)
            {
                return new RpcFailure(RpcFailureKind.Transient, current.Message);
            }
        }

        return null;
    }

    private RpcFailure? Classify(string message)
        => message.AsSpan().ContainsAny(_hardOverwhelmedMessages) ? new RpcFailure(RpcFailureKind.HardOverwhelmed, message)
            : message.AsSpan().ContainsAny(_softOverwhelmedMessages) ? new RpcFailure(RpcFailureKind.SoftOverwhelmed, message)
            : message.AsSpan().ContainsAny(_transientMessages) ? new RpcFailure(RpcFailureKind.Transient, message)
            : null;
}
