using ExpenseTracker.Backend.Auth;
using ExpenseTracker.Backend.Data;
using ExpenseTracker.Backend.Endpoints;
using ExpenseTracker.Backend.Grpc;
using ExpenseTracker.Backend.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenApi();
builder.Services.AddGrpc();
builder.Services.AddGrpcWeb(options => options.DefaultEnabled = true);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ISyncEngine, SyncEngine>();

builder.Services
    .AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization();

var connectionString = builder.Configuration.GetConnectionString("sqlite")
    ?? builder.Configuration.GetConnectionString("ExpenseDb")
    ?? "Data Source=expense-tracker.db";

builder.Services.AddDbContext<ExpenseDbContext>(options => options.UseSqlite(connectionString));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ExpenseDbContext>();
    await dbContext.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseGrpcWeb();
app.MapDefaultEndpoints();
app.MapExpenseEndpoints();
app.MapGrpcService<ExpenseSyncGrpcService>().EnableGrpcWeb();
app.MapGet("/", () => Results.Ok(new
{
    name = "Expense Tracker Backend",
    rest = "/api/v1/sync",
    grpc = "ExpenseSync.Sync"
}));

app.Run();
