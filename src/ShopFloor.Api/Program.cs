using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using ShopFloor.Api.Data;
using ShopFloor.Api.Features.Lines;
using ShopFloor.Api.Features.MachineEvents;
using ShopFloor.Api.Features.Machines;
using ShopFloor.Api.Features.Oee;
using ShopFloor.Api.Features.WorkOrders;
using ShopFloor.Domain.Oee;

var builder = WebApplication.CreateBuilder(args);

// Enums travel as text in JSON ("InProgress" instead of 1)
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new ShiftSchedule(TimeZoneInfo.FindSystemTimeZoneById(
    builder.Configuration["Plant:TimeZone"] ?? throw new InvalidOperationException("Setting 'Plant:TimeZone' is missing."))));

builder.Services.AddDbContext<ShopFloorDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("ShopFloor")));

builder.Services.AddScoped<MachineEventRecorder>();
builder.Services.AddHostedService<MachineEventConsumer>();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<ShopFloorDbContext>();

var app = builder.Build();

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // In Development, ASP.NET Core throws when it cannot read a parameter or the body.
    // That is the client's mistake (4xx), not a server error.
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ShopFloorDbContext>();
    await db.Database.MigrateAsync();
}

app.MapHealthChecks("/health");
app.MapLineEndpoints();
app.MapMachineEndpoints();
app.MapMachineEventEndpoints();
app.MapWorkOrderEndpoints();
app.MapOeeEndpoints();

app.Run();

// Exposes Program to WebApplicationFactory in the integration tests
public partial class Program;
