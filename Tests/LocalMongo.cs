using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MongoDB.Bson;
using MongoDB.Driver;

// Start a private, empty server and seed it on loopback with
// only the office's readWrite user. Never accept an external connection string.
internal sealed class LocalMongo : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("discovery-");
    private Process server;
    public readonly string Database = "synthetic_" + Guid.NewGuid().ToString("N");
    public readonly string Password = Guid.NewGuid().ToString("N");
    public const string User = "external-relations-discovery";
    public readonly int Port;

    public LocalMongo()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        server = Start("--noauth");
    }

    private Process Start(string mode) =>
        Process.Start(new ProcessStartInfo(Environment.GetEnvironmentVariable("MONGOD") ?? "mongod")
        {
            UseShellExecute = false,
            ArgumentList = { "--dbpath", directory.FullName, "--logpath", Path.Combine(directory.FullName, "server.log"),
                mode, "--bind_ip", "127.0.0.1", "--port", Port.ToString(), "--wiredTigerCacheSizeGB", "0.25" }
        })!;

    private async Task WaitForServer()
    {
        var log = Path.Combine(directory.FullName, "server.log");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!File.Exists(log) || !File.ReadAllText(log).Contains("Waiting for connections"))
        {
            if (server.HasExited) throw new InvalidOperationException("Disposable mongod failed to start.");
            await Task.Delay(100, timeout.Token);
        }
    }

    public async Task Initialize()
    {
        await WaitForServer();
        using var setup = new MongoClient($"mongodb://127.0.0.1:{Port}");
        await setup.GetDatabase("admin").RunCommandAsync<BsonDocument>(new BsonDocument
        {
            { "createUser", User }, { "writeConcern", new BsonDocument("j", true) }, { "pwd", Password },
            { "roles", new BsonArray { new BsonDocument { { "role", "readWrite" }, { "db", Database } } } }
        });
        // Restart the same disposable data directory with enforcement before any application access.
        server.Kill();
        server.WaitForExit();
        server.Dispose();
        File.Move(Path.Combine(directory.FullName, "server.log"), Path.Combine(directory.FullName, "seed.log"));
        server = Start("--auth");
        await WaitForServer();
    }

    public MongoClient Connect() => new($"mongodb://{User}:{Password}@127.0.0.1:{Port}/?authSource=admin");

    public void Dispose()
    {
        if (!server.HasExited) server.Kill();
        server.WaitForExit();
        server.Dispose();
        directory.Delete(true);
    }
}
