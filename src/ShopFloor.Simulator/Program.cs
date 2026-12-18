using ShopFloor.Simulator;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<SimulationOptions>(builder.Configuration.GetSection("Simulation"));

builder.Services.AddHttpClient<ShopFloorApiClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Api:BaseUrl"]
        ?? throw new InvalidOperationException("Setting 'Api:BaseUrl' is missing.")));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<MachineEventPublisher>();
builder.Services.AddHostedService<SimulatorWorker>();

builder.Build().Run();
