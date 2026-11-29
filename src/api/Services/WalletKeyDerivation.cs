using Farsight.Common;
using Farsight.Rpc.Api.Persistence.Entities;
using Keysmith.Net.BIP;
using Keysmith.Net.EC;
using Keysmith.Net.ED;
using Keysmith.Net.SLIP;
using System.Security.Cryptography;

namespace Farsight.Rpc.Api.Services;

public sealed partial class WalletKeyDerivation : Singleton
{
    /// <summary>
    /// Stored Secp256k1 public keys are the raw big-endian X || Y coordinates without the SEC1 prefix.
    /// </summary>
    public const int SECP256K1_PUBLIC_KEY_LENGTH = 64;

    [Inject]
    private readonly WalletMnemonicEncryption _encryption;

    public byte[] DerivePublicKey(
        WalletCurve curve,
        ReadOnlySpan<byte> encryptedMnemonic,
        string derivationPath
    )
    {
        byte[] privateKey = DerivePrivateKey(curve, encryptedMnemonic, derivationPath);

        try
        {
            switch(curve)
            {
                case WalletCurve.Secp256k1:
                    // Keysmith returns SEC1 uncompressed 0x04 || X || Y (big-endian); store the 64-byte X || Y.
                    Span<byte> uncompressedPublicKey = stackalloc byte[Secp256k1.Instance.UncompressedPublicKeyLength];
                    Secp256k1.Instance.MakeUncompressedPublicKey(privateKey, uncompressedPublicKey);

                    if(uncompressedPublicKey.Length != SECP256K1_PUBLIC_KEY_LENGTH + 1 || uncompressedPublicKey[0] != 0x04)
                    {
                        throw new InvalidOperationException("Unexpected Secp256k1 uncompressed public key encoding.");
                    }

                    return uncompressedPublicKey[1..].ToArray();
                case WalletCurve.Ed25519:
                    byte[] publicKey = new byte[ED25519.Instance.PublicKeyLength];
                    ED25519.Instance.MakePublicKey(privateKey, publicKey);
                    return publicKey;
                default:
                    throw new InvalidOperationException($"Unsupported wallet curve '{curve}'.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKey);
        }
    }

    public byte[] DerivePrivateKey(
        WalletCurve curve,
        ReadOnlySpan<byte> encryptedMnemonic,
        string derivationPath
    )
    {
        string mnemonic = _encryption.Decrypt(encryptedMnemonic);
        byte[] privateKey = new byte[32];
        Span<byte> seed = stackalloc byte[64];
        Span<byte> chainCode = stackalloc byte[32];

        try
        {
            if(!BIP39.TryMnemonicToSeed(seed, mnemonic))
            {
                throw new InvalidOperationException("Failed to derive the wallet seed.");
            }

            bool derived = curve switch
            {
                WalletCurve.Secp256k1 => Slip10.TryDerivePath(Secp256k1.Instance, seed, privateKey, chainCode, derivationPath),
                WalletCurve.Ed25519 => Slip10.TryDerivePath(ED25519.Instance, seed, privateKey, chainCode, derivationPath),
                _ => throw new InvalidOperationException($"Unsupported wallet curve '{curve}'."),
            };

            return derived
                ? privateKey
                : throw new InvalidOperationException($"Failed to derive the {curve} private key.");
        }
        catch
        {
            CryptographicOperations.ZeroMemory(privateKey);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
            CryptographicOperations.ZeroMemory(chainCode);
        }
    }
}
