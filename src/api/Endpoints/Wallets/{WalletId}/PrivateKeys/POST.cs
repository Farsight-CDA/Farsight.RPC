using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Cryptography;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Api.Services;
using FastEndpoints;
using FluentValidation;
using Keysmith.Net.BIP;
using Keysmith.Net.SLIP;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Globalization;
using System.Text;

namespace Farsight.Rpc.Api.Endpoints.Wallets.PrivateKeys;

public sealed class POST(AppDbContext dbContext, WalletKeyDerivation keyDerivation) : Endpoint<POST.Request, POST.Response>
{
    public sealed record Request(
        [property: RouteParam] Guid WalletId,
        WalletCurve Curve,
        WalletAddressFormat AddressFormat,
        string DerivationPath,
        Guid GroupId
    )
    {
        public sealed class Validator : FastEndpoints.Validator<Request>
        {
            public Validator()
            {
                RuleFor(x => x.Curve)
                    .Must(static curve => Enum.IsDefined(curve))
                    .WithMessage("Unsupported wallet curve.");

                RuleFor(x => x.AddressFormat)
                    .Cascade(CascadeMode.Stop)
                    .Must(static addressFormat => Enum.IsDefined(addressFormat))
                    .WithMessage("Unsupported wallet address format.")
                    .Must(static (request, addressFormat) =>
                        !Enum.IsDefined(request.Curve)
                        || IsCompatible(request.Curve, addressFormat))
                    .WithMessage("Selected wallet curve and address format are incompatible.");

                RuleFor(x => x.DerivationPath)
                    .Cascade(CascadeMode.Stop)
                    .NotEmpty()
                    .WithMessage("Derivation path is required.")
                    .Must(IsValidDerivationPath)
                    .WithMessage("Derivation path must be valid for the selected curve.");
            }

            private static bool IsValidDerivationPath(Request request, string derivationPath)
            {
                uint[] path = new uint[BIP44.GetPathLength(derivationPath)];
                return BIP44.TryParse(derivationPath, path, out _)
                    && (request.Curve != WalletCurve.Ed25519
                        || path.All(index => index >= Slip10.HARDENED_OFFSET));
            }

            private static bool IsCompatible(WalletCurve curve, WalletAddressFormat addressFormat)
                => (curve, addressFormat) switch
                {
                    (WalletCurve.Secp256k1, WalletAddressFormat.Evm) => true,
                    (WalletCurve.Secp256k1, WalletAddressFormat.Cosmos) => true,
                    (WalletCurve.Ed25519, WalletAddressFormat.Solana) => true,
                    _ => false,
                };
        }
    }

    public new sealed record Response(
        Guid Id,
        WalletCurve Curve,
        string DerivationPath,
        byte[] PublicKey,
        WalletAddressFormat AddressFormat,
        string Address,
        Guid GroupId
    );

    public override void Configure()
    {
        Post("/api/Wallets/{WalletId}/PrivateKeys");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        byte[]? encryptedMnemonic = await dbContext.Wallets
            .Where(wallet => wallet.Id == req.WalletId)
            .Select(wallet => wallet.EncryptedMnemonic)
            .SingleOrDefaultAsync(ct);

        if(encryptedMnemonic is null)
        {
            ThrowError("Wallet not found.", StatusCodes.Status404NotFound);
        }

        Guid? groupId = req.GroupId == Guid.Empty ? null : req.GroupId;

        if(groupId is not null
            && !await dbContext.WalletPrivateKeyGroups.AnyAsync(
                group => group.WalletId == req.WalletId && group.Id == groupId,
                ct))
        {
            ThrowError("Private key group not found.", StatusCodes.Status404NotFound);
        }

        string derivationPath = NormalizeDerivationPath(req.DerivationPath);
        byte[] publicKey = keyDerivation.DerivePublicKey(req.Curve, encryptedMnemonic, derivationPath);

        var privateKey = new WalletPrivateKey
        {
            Id = Guid.NewGuid(),
            WalletId = req.WalletId,
            Curve = req.Curve,
            DerivationPath = derivationPath,
            AddressFormat = req.AddressFormat,
            PublicKey = publicKey,
            GroupId = groupId,
        };

        dbContext.WalletPrivateKeys.Add(privateKey);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ThrowError("A key with this derivation path already exists in the wallet.", StatusCodes.Status409Conflict);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            ThrowError("Private key group not found.", StatusCodes.Status404NotFound);
        }

        await Send.OkAsync(new Response(
            privateKey.Id,
            privateKey.Curve,
            privateKey.DerivationPath,
            privateKey.PublicKey,
            privateKey.AddressFormat,
            WalletAddressFormatter.FormatAddress(privateKey.AddressFormat, privateKey.PublicKey),
            privateKey.GroupId ?? Guid.Empty
        ), ct);
    }

    private static string NormalizeDerivationPath(string derivationPath)
    {
        uint[] indexes = BIP44.Parse(derivationPath);
        var builder = new StringBuilder("m", indexes.Length * 4);

        foreach(uint index in indexes)
        {
            _ = index >= Slip10.HARDENED_OFFSET
                ? builder.Append(CultureInfo.InvariantCulture, $"/{index - Slip10.HARDENED_OFFSET}'")
                : builder.Append(CultureInfo.InvariantCulture, $"/{index}");
        }

        return builder.ToString();
    }
}
