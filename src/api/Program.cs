using Farsight.Common;
using Farsight.Common.Hosting;
using Farsight.Rpc.Api;
using Farsight.Rpc.Api.Common;

var builder = WebApplication.CreateBuilder(args);

_ = builder
    .AddFarsightConfiguration(typeof(App).Assembly)
    .AddFarsightApi(startupTimeout: TimeSpan.FromMinutes(5))
    .AddApplication<Startup>();

App.ConfigureServices(builder);

_ = builder.AddFarsightInstrumentation(
    "Farsight.RPC",
    static metrics => metrics
        .AddMeter(Diagnostics.METER_NAME)
        .AddMeter(EtherSharp.Common.Diagnostics.METER_NAME)
);

App.ConfigureAuth(builder);

var app = builder.Build();
App.Configure(app);

return await app.RunFarsightAsync();
