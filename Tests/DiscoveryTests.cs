using Record = ExternalRelations.Record;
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

public partial class DiscoveryTests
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
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Engagements());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.SaveEngagement(null, 0, new("x", "y", [], [], [])));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Browse());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Find("unknown"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Save(null, 0, new(), Initial));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.SaveInterest("unknown", 0, null, new("x"), new([])));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.SaveIntention("unknown", 0, null, new("x", [], new()), [], new([])));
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

    [Fact]
    public async Task PlanningPreservesEvidenceAndScopedHistory()
    {
        session.Admin = true;
        using var mongo = new LocalMongo();
        await mongo.Initialize();
        string id;
        using (var first = mongo.Connect())
        {
            var db = first.GetDatabase(mongo.Database);
            var service = Open(db);
            id = await service.Save(null, 0, new("Synthetic college"), Initial);
            var other = await service.Save(null, 0, new("Synthetic lab"), Initial);
            var records = db.GetCollection<Record>("discovery_v1");
            await records.UpdateOneAsync(x => x.Id == id, Builders<Record>.Update
                .Unset(x => x.Interests).Unset(x => x.Intentions).Unset(x => x.PlanningVersion));
            Assert.Empty((await service.Find(id))!.CurrentInterests());
            Assert.Empty((await service.Find(id))!.CurrentIntentions());
            var proof = new Support([(await service.Find(id))!.History.Single().Key], "knowledge:test");
            foreach (var foreign in new[] { Open(db, "elsewhere"), Open(db, deployment: "elsewhere") })
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    foreign.SaveInterest(id, 0, null, new("Wrong scope"), proof));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveInterest(other, 0, null, new("Wrong subject"), proof));
            var key = await service.SaveInterest(id, 0, null, new("Teaching", Rationale: "Shared curriculum"), proof);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveInterest(id, 0, null, new("Stale"), proof));
            await service.SaveInterest(id, 1, null, new("Open source"), proof);
            var draft = new Intention("Explore collaboration", [], new());
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveIntention(other, 0, null, draft, [1], new([])));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveIntention(id, 2, null, draft, [], proof));
            var intent = await service.SaveIntention(id, 2, null, draft, [1, 2], proof);
            Task<string> Change(int version, Stage state) =>
                service.SaveIntention(id, version, intent, draft with { State = state }, [1, 2], proof);
            await Assert.ThrowsAsync<ArgumentException>(() => Change(3, Stage.Ready));
            draft = draft with { Objectives = ["Identify representative", "Assess mutual interest"],
                Plan = new("Explore workshop", Questions: "Which department?", NextSteps: "Review syllabus") };
            await Change(3, Stage.Draft);
            await Change(4, Stage.Ready);
            await Change(5, Stage.Deferred);
            await Assert.ThrowsAsync<ArgumentException>(() => Change(6, Stage.Ready));
            await Change(6, Stage.Draft);
            await Change(7, Stage.Withdrawn);
            await Assert.ThrowsAsync<ArgumentException>(() => Change(8, Stage.Draft));
            await service.SaveInterest(id, 8, key, new("Updated interest"), proof);
            await service.Save(id, 1, new("Revised name"), new("retraction", "Identification withdrawn", Basis.Observation));
        }
        using var second = mongo.Connect();
        var database = second.GetDatabase(mongo.Database);
        var saved = (await Open(database).Find(id))!;
        Assert.Equal(2, saved.CurrentInterests().Count());
        Assert.Equal(2, saved.Version);
        var final = Assert.Single(saved.CurrentIntentions());
        Assert.Equal(new[] { 1, 2 }, final.Interests);
        Assert.Equal("Teaching", saved.Interests.Single(x => x.Number == final.Interests[0]).Value.Title);
        Assert.Equal(saved.History[0].Key, Assert.Single(final.Support.Observations));
        Assert.Equal("Synthetic college", saved.History[0].Snapshot.Name);
        Assert.Equal("Which department?", final.Value.Plan.Questions);
        Assert.Equal(2, final.Value.Objectives.Length);
        Assert.Equal(new[] { Stage.Draft, Stage.Draft, Stage.Ready, Stage.Deferred, Stage.Draft, Stage.Withdrawn },
            saved.Intentions.Select(x => x.Value.State));
        Assert.All(saved.Intentions, x => {
            Assert.Equal("recorder", x.By.Identity);
            Assert.Equal("test-issuer", x.By.Issuer);
            Assert.Equal(DateTimeKind.Utc, x.By.RecordedUtc.Kind);
        });
        Assert.Equal("discovery_v1", Assert.Single(await (await database.ListCollectionNamesAsync()).ToListAsync()));
        await RenderAfterRestart(mongo, id, "Explore collaboration");
    }

    private async Task RenderAfterRestart(LocalMongo mongo, string id, string expected = "Observation history", string? engagement = null, string? intention = null)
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
        if (engagement != null)
        {
            await VerifyEngagementPages(renderer, html, id, engagement, intention!);
            return;
        }
        Assert.Contains("Identification withdrawn", html);
        Assert.Contains("Possible match", html);
        Assert.Contains(expected, html);
        Assert.Contains("test-issuer", html);
    }
}
