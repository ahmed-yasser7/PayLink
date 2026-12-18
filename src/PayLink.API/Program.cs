using Microsoft.EntityFrameworkCore;

using PayLink.API;
using PayLink.API.Callbacks;
using PayLink.Infrastructure;
using PayLink.Infrastructure.Accounts;
using PayLink.Infrastructure.Audit;
using PayLink.Infrastructure.Billers;
using PayLink.Infrastructure.Fraud;
using PayLink.Infrastructure.Notifications;
using PayLink.Infrastructure.Payments;
using PayLink.Infrastructure.Persistence;

using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddPayLinkOptions(builder.Configuration);
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddAccounts();
builder.Services.AddNotifications();
builder.Services.AddAuditLog();
builder.Services.AddBillerAdapters(builder.Configuration);
builder.Services.AddFraudChain();
builder.Services.AddPaymentProcessing();
var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();
    await db.Database.MigrateAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

//app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
app.MapTopUpNetCallback();
app.MapHealthChecks("/health");

app.Run();

public partial class Program { }