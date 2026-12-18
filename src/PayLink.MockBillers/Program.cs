using System.Text.Json.Serialization;

using PayLink.MockBillers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton<SwitchBoard>();
builder.Services.AddSingleton<MockStore>();
builder.Services.AddHttpClient();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapElectroCo();
app.MapElectroCoV2();
app.MapAquaCo();
app.MapTopUpNet();
app.MapAdmin();

app.Run();

public partial class Program { }