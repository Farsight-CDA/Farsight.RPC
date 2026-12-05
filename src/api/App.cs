using Farsight.Rpc.Api.Common;
using Farsight.Rpc.Api.Configuration;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Types;
using FastEndpoints;
using FastEndpoints.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text.Json.Serialization;

namespace Farsight.Rpc.Api;

public static class App
{
    public static void ConfigureServices(WebApplicationBuilder builder)
    {
        builder.Services.AddFastEndpoints();
        builder.Services.AddHttpClient();

        builder.Services.AddDbContext<AppDbContext>((provider, options) =>
            options.UseNpgsql(provider.GetRequiredService<DatabaseConfiguration>().ConnectionString));
    }

    public static void ConfigureAuth(WebApplicationBuilder builder)
    {
        var jwtConfiguration = builder.Configuration
            .GetRequiredSection(JwtConfiguration.SECTION_NAME)
            .Get<JwtConfiguration>() ?? throw new InvalidOperationException("The Jwt configuration section is required.");

        builder.Services.AddOptions<JwtCreationOptions>()
            .Configure(options =>
            {
                options.SigningKey = jwtConfiguration.Secret;
                options.Issuer = jwtConfiguration.Issuer;
                options.Audience = jwtConfiguration.Audience;
            });

        builder.Services
            .AddAuthenticationJwtBearer(
                signingOptions => signingOptions.SigningKey = jwtConfiguration.Secret,
                bearerOptions =>
                {
                    var tokenValidationParameters = bearerOptions.TokenValidationParameters ??= new TokenValidationParameters();
                    tokenValidationParameters.ValidateIssuer = true;
                    tokenValidationParameters.ValidIssuer = jwtConfiguration.Issuer;
                    tokenValidationParameters.ValidateAudience = true;
                    tokenValidationParameters.ValidAudience = jwtConfiguration.Audience;
                    tokenValidationParameters.ValidateIssuerSigningKey = true;
                    tokenValidationParameters.ValidateLifetime = true;
                    tokenValidationParameters.ClockSkew = TimeSpan.FromMinutes(1);
                })
            .AddAuthorization();
    }

    public static void Configure(WebApplication app)
    {
        if(!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler();
            app.UseHsts();
        }

        app.UseForwardedHeaders();

        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpoints(x =>
        {
            FarsightRpcJson.ConfigureJsonConverters(x.Serializer.Options);
            x.Serializer.Options.Converters.Add(new JsonStringEnumConverter<WalletCurve>());
            x.Serializer.Options.Converters.Add(new JsonStringEnumConverter<WalletAddressFormat>());
        });

        // The UI is built into wwwroot by docker/api.Dockerfile
        app.MapStaticAssets();
        app.MapFallback("/api/{**path}", static (string path) => Results.NotFound());
        app.MapFallbackToFile("index.html");
    }
}
