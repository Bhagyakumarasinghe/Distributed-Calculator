using CalculatorServer.Services;
using Shared;
using Microsoft.Extensions.Logging;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddGrpc();
builder.Services.AddLogging(configure => configure.AddConsole());

// Register VectorClock
builder.Services.AddSingleton<VectorClock>(provider => 
    new VectorClock(
        nodeId: "calculator-server-1", 
        logger: msg => provider.GetRequiredService<ILogger<VectorClock>>().LogInformation(msg)
    )
);

var app = builder.Build();

// Configure the HTTP request pipeline
app.MapGrpcService<CalculatorService>();
app.MapGet("/", () => "Communication with gRPC endpoints must be made through a gRPC client.");

app.Run();