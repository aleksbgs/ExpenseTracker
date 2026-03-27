using ExpenseTracker.Backend.Auth;
using ExpenseTracker.Backend.Data;
using ExpenseTracker.Backend.Endpoints;
using ExpenseTracker.Backend.Grpc;
using ExpenseTracker.Backend.Services;
using Grpc.AspNetCore.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using System.Data;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenApi();
builder.Services.AddGrpc();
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
    await BootstrapMigrationHistoryIfNeededAsync(dbContext);
    await dbContext.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseGrpcWeb(new GrpcWebOptions { DefaultEnabled = true });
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

static async Task BootstrapMigrationHistoryIfNeededAsync(ExpenseDbContext dbContext)
{
    if (!dbContext.Database.IsSqlite())
    {
        return;
    }

    const string initialMigrationId = "20260327090158_InitialCreate";
    const string initialProductVersion = "10.0.5";

    var connection = dbContext.Database.GetDbConnection();
    var shouldCloseConnection = connection.State != ConnectionState.Open;

    if (shouldCloseConnection)
    {
        await connection.OpenAsync();
    }

    try
    {
        await using var hasExpensesTableCommand = connection.CreateCommand();
        hasExpensesTableCommand.CommandText =
            "SELECT COUNT(*) FROM \"sqlite_master\" WHERE \"type\" = 'table' AND \"name\" = 'expenses';";

        var hasExpensesTable = Convert.ToInt32(await hasExpensesTableCommand.ExecuteScalarAsync()) > 0;
        if (!hasExpensesTable)
        {
            return;
        }

        await using var createHistoryTableCommand = connection.CreateCommand();
        createHistoryTableCommand.CommandText =
            """
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                "ProductVersion" TEXT NOT NULL
            );
            """;
        await createHistoryTableCommand.ExecuteNonQueryAsync();

        await using var hasInitialMigrationCommand = connection.CreateCommand();
        hasInitialMigrationCommand.CommandText =
            "SELECT COUNT(*) FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = $migrationId;";
        var migrationIdParameter = hasInitialMigrationCommand.CreateParameter();
        migrationIdParameter.ParameterName = "$migrationId";
        migrationIdParameter.Value = initialMigrationId;
        hasInitialMigrationCommand.Parameters.Add(migrationIdParameter);

        var hasInitialMigration = Convert.ToInt32(await hasInitialMigrationCommand.ExecuteScalarAsync()) > 0;
        if (hasInitialMigration)
        {
            return;
        }

        await using var insertInitialMigrationCommand = connection.CreateCommand();
        insertInitialMigrationCommand.CommandText =
            """
            INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
            VALUES ($migrationId, $productVersion);
            """;
        var insertMigrationIdParameter = insertInitialMigrationCommand.CreateParameter();
        insertMigrationIdParameter.ParameterName = "$migrationId";
        insertMigrationIdParameter.Value = initialMigrationId;
        insertInitialMigrationCommand.Parameters.Add(insertMigrationIdParameter);

        var productVersionParameter = insertInitialMigrationCommand.CreateParameter();
        productVersionParameter.ParameterName = "$productVersion";
        productVersionParameter.Value = initialProductVersion;
        insertInitialMigrationCommand.Parameters.Add(productVersionParameter);

        await insertInitialMigrationCommand.ExecuteNonQueryAsync();
    }
    finally
    {
        if (shouldCloseConnection)
        {
            await connection.CloseAsync();
        }
    }
}
