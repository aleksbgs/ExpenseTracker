using System.IO;

var builder = DistributedApplication.CreateBuilder(args);

var sqliteDataPath = Path.GetFullPath(
    Path.Combine(builder.AppHostDirectory, "..", ".aspire-data", "sqlite"));

Directory.CreateDirectory(sqliteDataPath);

var sqlite = builder.AddSqlite(
    name: "sqlite",
    databasePath: sqliteDataPath,
    databaseFileName: "expense-tracker.db");

builder.AddProject<Projects.ExpenseTracker_Backend>("backend")
    .WithReference(sqlite)
    .WithEndpoint("http", endpoint =>
    {
        endpoint.TargetPort = 5019;
        endpoint.Port = 5019;
        endpoint.IsExternal = true;
        endpoint.IsProxied = false;
    })
    .WithEndpoint("https", endpoint =>
    {
        endpoint.TargetPort = 7024;
        endpoint.Port = 7024;
        endpoint.IsExternal = true;
        endpoint.IsProxied = false;
    })
    .WithExternalHttpEndpoints();

builder.Build().Run();
