using EtherSharp.Common.Converters.Json;
using System.Text.Json.Serialization;

namespace Farsight.Rpc.Types;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true,
    Converters = [typeof(HexStringByteArrayConverter)]
)]
[JsonSerializable(typeof(ApiKeyEvmRpcsDto))]
[JsonSerializable(typeof(ApiKeySvmRpcsDto))]
[JsonSerializable(typeof(RpcCapabilityError))]
[JsonSerializable(typeof(RpcProbeResult))]
[JsonSerializable(typeof(WalletInfoDto))]
[JsonSerializable(typeof(WalletSignRequestDto))]
[JsonSerializable(typeof(WalletSignResponseDto))]
public partial class FarsightRpcJsonContext : JsonSerializerContext
{
}
