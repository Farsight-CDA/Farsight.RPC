using EtherSharp.RPC.Transport;
using System.Runtime.CompilerServices;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Identifies an RPC tag registered on an <see cref="EvmRpcTransportBuilder"/>.
/// </summary>
public readonly struct EvmRpcTag : IEquatable<EvmRpcTag>
{
    internal IRPCTransport? Transport { get; }

    internal EvmRpcTag(IRPCTransport transport)
    {
        Transport = transport;
    }

    public bool Equals(EvmRpcTag other)
        => ReferenceEquals(Transport, other.Transport);

    public override bool Equals(object? obj)
        => obj is EvmRpcTag other && Equals(other);

    public override int GetHashCode()
        => RuntimeHelpers.GetHashCode(Transport);

    public static bool operator ==(EvmRpcTag left, EvmRpcTag right)
        => left.Equals(right);

    public static bool operator !=(EvmRpcTag left, EvmRpcTag right)
        => !left.Equals(right);
}
