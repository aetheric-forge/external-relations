using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using AethericForge.Runtime.Models.Institutions;
using ExternalRelations;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Xunit;

public class DiscoveryTests
{
    private sealed class Navigation : NavigationManager
    {
        public Navigation() => Initialize("https://localhost/", "https://localhost/external-relations");
    }

    private sealed class Faculty(InstitutionContext context) : InstitutionBase(context);
    private sealed class Session : AuthenticationStateProvider
    {
        public bool Admin { get; set; }
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            var identity = new ClaimsIdentity("synthetic");
            identity.AddClaim(new Claim("sub", "recorder", ClaimValueTypes.String, "test-issuer"));
            if (Admin) identity.AddClaim(new Claim("admin", "true"));
            return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
        }
    }

    private readonly Session session = new();
    private readonly ServiceProvider services = new ServiceCollection().AddLogging()
        .AddAuthorizationCore(o => o.AddPolicy("research", p => p.RequireClaim("admin"))).BuildServiceProvider();
    private Discovery Open(IMongoDatabase db, string owner = "faculty", string deployment = "office") =>
        new(new Catalogue(db, owner, deployment), session, services.GetRequiredService<IAuthorizationService>(), "research");

    private static MongoClient Client() => new("mongodb://127.0.0.1:37182/?serverSelectionTimeoutMS=3000");
    private static readonly Evidence Initial = new("public directory", "Possible match", Basis.Assertion,
        new DateOnly(2025, 3, 1), "uncertain", "knowledge:synthetic", "archive:synthetic");

    [Fact]
    public async Task UnauthorizedOperationsStopBeforeStorage()
    {
        using var client = Client();
        var denied = Open(client.GetDatabase("unused"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Browse());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Find("unknown"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Save(null, 0, new(), Initial));
    }

    [Fact]
    public void OrganizationResolvesOnlyOnOwner()
    {
        var factory = Assert.Single(new Package().GetOrganizationFactories());
        Assert.Empty(new Package().GetFactories());
        using var client = Client();
        using var provider = new ServiceCollection().AddSingleton(new Catalogue(client.GetDatabase("unused"),
            "faculty", "office")).BuildServiceProvider();
        var owner = new Faculty(new(factory.Template, provider));
        var other = new Faculty(new(factory.Template, provider));
        var office = factory.Create(owner, provider);
        owner.RegisterOrganization(factory.OrganizationId, office);
        Assert.Same(owner, owner.ResolveOrganization<AethericForge.Runtime.Abstractions.Interfaces.Institutions.IOrganization>(
            "external-relations").Context.Owner);
        Assert.Throws<ArgumentException>(() => other.RegisterOrganization(factory.OrganizationId, office));
    }

    [Fact]
    public async Task ReloadPreservesUncertainHistoryAndIsolation()
    {
        session.Admin = true;
        using var mongo = new LocalMongo();
        await mongo.Initialize();
        var database = mongo.Database;
        var person = new Profile("Example", Classification.Person, Identifiers: "unconfirmed");
        var collective = person with { Kind = Classification.Organization };
        Assert.True(Discovery.PossibleDuplicate(person, collective));
        string id;
        using (var first = mongo.Connect())
        {
            var research = Open(first.GetDatabase(database));
            await Assert.ThrowsAsync<ArgumentException>(() => research.Save(null, 0, person, Initial with { Source = " " }));
            id = await research.Save(null, 0, person, Initial);
            Assert.NotEqual(id, await research.Save(null, 0, collective, Initial));
            await research.Save(id, 1, new Profile(), new("retraction", "Identification withdrawn", Basis.Observation));
            await Assert.ThrowsAsync<InvalidOperationException>(() => research.Save(id, 1, person, Initial));
        }
        using var second = mongo.Connect();
        await Assert.ThrowsAsync<MongoCommandException>(() => second.GetDatabase("unrelated").ListCollectionNamesAsync());
        var db = second.GetDatabase(database);
        var reloaded = Open(db);
        Assert.Equal(2, (await reloaded.Browse()).Count);
        var record = (await reloaded.Find(id))!;
        Assert.Equal(id, record.Reference.Key);
        Assert.Equal(new Profile(), record.Current);
        Assert.Equal(2, record.History.Length);
        var original = record.History[0];
        Assert.Equal(person, original.Snapshot);
        Assert.Equal(Initial, original.Evidence);
        Assert.Equal(record.Reference.Created, original.By);
        Assert.Equal("recorder", original.By.Identity);
        Assert.Equal("test-issuer", original.By.Issuer);
        Assert.Equal(id, original.SubjectKey);
        Assert.Equal(original.Key, record.History[1].Supersedes);
        foreach (var foreign in new[] { Open(db, "other"), Open(db, deployment: "other") })
        {
            Assert.Null(await foreign.Find(id));
            Assert.Empty(await foreign.Browse());
            await Assert.ThrowsAsync<InvalidOperationException>(() => foreign.Save(id, 2, person, Initial));
        }
        await RenderAfterRestart(mongo, id);
        Assert.Equal(new[] { "discovery_v1" }, await (await db.ListCollectionNamesAsync()).ToListAsync());
    }

    private async Task RenderAfterRestart(LocalMongo mongo, string id)
    {
        var factory = new Factory();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ExternalRelations:OwnerDeploymentId"] = "faculty",
            ["ExternalRelations:ExpectedOwnerDeploymentId"] = "faculty",
            ["ExternalRelations:DeploymentId"] = "office",
            ["ExternalRelations:ExpectedDatabase"] = mongo.Database,
            ["ExternalRelations:MongoDb:DatabaseName"] = mongo.Database,
            ["ExternalRelations:MongoDb:Host"] = "127.0.0.1",
            ["ExternalRelations:MongoDb:Port"] = mongo.Port.ToString(),
            ["ExternalRelations:MongoDb:AuthenticationDatabase"] = "admin",
            ["ExternalRelations:MongoDb:Username"] = LocalMongo.User,
            ["ExternalRelations:MongoDb:Password"] = mongo.Password
        }).Build();
        Faculty? owner = null;
        var registrations = new ServiceCollection().AddLogging()
            .AddSingleton<NavigationManager>(new Navigation())
            .AddSingleton<AuthenticationStateProvider>(session)
            .AddAuthorizationCore(o => o.AddPolicy("ExternalRelations.Administrator", p => p.RequireClaim("admin")));
        factory.ConfigureWebServices(registrations, config, _ => owner);
        using var host = registrations.BuildServiceProvider();
        owner = new Faculty(new(factory.Template, host));
        owner.RegisterOrganization(factory.OrganizationId, factory.Create(owner, host));
        using var scope = host.CreateScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Workspace>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["Id"] = id }))).ToHtmlString());
        Assert.Contains("Identification withdrawn", html);
        Assert.Contains("Possible match", html);
        Assert.Contains("test-issuer", html);
    }
}
