using EtherSharp.Common.Converters.Json;
using System.Text.Json.Serialization;

namespace Farsight.Chains;

[JsonSourceGenerationOptions(Converters = [typeof(AddressConverter), typeof(Bytes32Converter)])]
[JsonSerializable(typeof(EvmChainMetadata))]
internal sealed partial class ChainsJsonContext : JsonSerializerContext
{
}
