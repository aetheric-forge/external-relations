using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using MongoDB.Driver;

namespace ExternalRelations;

public enum Classification { Person, Organization }
public enum Basis { Assertion, Observation, EstablishedFact }
public sealed record Profile(string? Name = null, Classification? Kind = null, string? Description = null,
    string? Identifiers = null, string? Websites = null, string? ProfessionalContacts = null);
public sealed record Attribution(string Identity, string Issuer, DateTime RecordedUtc);
public sealed record SubjectReference(string Key, string Owner, string Deployment, Attribution Created, string Source);
public sealed record Evidence(string Source, string Note, Basis Basis, DateOnly? Observed = null,
    string? Qualification = null, string? KnowledgeReference = null, string? ArchiveReference = null);
public sealed record Observation(string Key, string SubjectKey, Attribution By, Evidence Evidence,
    Profile Snapshot, string? Supersedes);
public sealed partial record Record(string Id, SubjectReference Reference, Profile Current, Observation[] History, int Version);

internal sealed partial class Catalogue(IMongoDatabase database, string owner, string deployment)
{
    private readonly IMongoCollection<Record> records = database.GetCollection<Record>("discovery_v1");
    private readonly FilterDefinition<Record> scope = Builders<Record>.Filter.Where(
        x => x.Reference.Owner == owner && x.Reference.Deployment == deployment);

    public async Task<List<Record>> Browse()
    {
        await records.Indexes.CreateOneAsync(new CreateIndexModel<Record>(Builders<Record>.IndexKeys
            .Ascending(x => x.Reference.Owner).Ascending(x => x.Reference.Deployment)
            .Descending(x => x.Reference.Created.RecordedUtc)));
        return await records.Find(scope).SortByDescending(x => x.Reference.Created.RecordedUtc).ToListAsync();
    }

    private FilterDefinition<Record> Match(string id) => scope & Builders<Record>.Filter.Eq(x => x.Id, id);
    public Task<Record> Find(string id) => records.Find(Match(id)).SingleOrDefaultAsync();

    public async Task<string> Save(string? id, int version, Profile profile, Evidence evidence, Attribution by)
    {
        if (string.IsNullOrWhiteSpace(evidence.Source) || string.IsNullOrWhiteSpace(evidence.Note)
            || !Enum.IsDefined(evidence.Basis) || (profile.Kind is {} kind && !Enum.IsDefined(kind)))
            throw new ArgumentException("Supply a source, research note and valid classification and basis.");
        string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        profile = new(Clean(profile.Name), profile.Kind, Clean(profile.Description), Clean(profile.Identifiers),
            Clean(profile.Websites), Clean(profile.ProfessionalContacts));
        var key = id ?? Guid.NewGuid().ToString("N");
        var prior = id is null ? null : await Find(key);
        if (id != null && (prior == null || prior.Version != version))
            throw new InvalidOperationException("Record unavailable or changed. Reload before saving.");
        var entry = new Observation(Guid.NewGuid().ToString("N"), key, by, evidence, profile,
            prior?.History.Last().Key);
        if (prior == null)
        {
            var reference = new SubjectReference(key, owner, deployment, by, evidence.Source);
            await records.InsertOneAsync(new(key, reference, profile, [entry], 1));
        }
        else
        {
            var result = await records.UpdateOneAsync(Match(key) & Builders<Record>.Filter.Eq(x => x.Version, version),
                Builders<Record>.Update.Set(x => x.Current, profile).Push(x => x.History, entry).Inc(x => x.Version, 1));
            if (result.MatchedCount != 1) throw new InvalidOperationException("Concurrent edit. Reload before saving.");
        }
        return key;
    }
}

public sealed partial class Discovery
{
    private readonly Catalogue store;
    private readonly AuthenticationStateProvider authentication;
    private readonly IAuthorizationService authorization;
    private readonly string policy;

    internal Discovery(Catalogue store, AuthenticationStateProvider authentication,
        IAuthorizationService authorization, string policy) =>
        (this.store, this.authentication, this.authorization, this.policy) = (store, authentication, authorization, policy);

    private async Task<Attribution> Recorder()
    {
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        var identity = user.Identities.FirstOrDefault(i => i.IsAuthenticated);
        var subject = identity?.FindFirst("sub") ?? identity?.FindFirst(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject?.Value) || !(await authorization.AuthorizeAsync(user, policy)).Succeeded)
            throw new UnauthorizedAccessException();
        return new(subject.Value, subject.Issuer, DateTime.UtcNow);
    }

    public async Task<List<Record>> Browse()
    {
        await Recorder();
        return await store.Browse();
    }

    public async Task<Record?> Find(string id)
    {
        await Recorder();
        return await store.Find(id);
    }

    public async Task<string> Save(string? id, int version, Profile profile, Evidence evidence) =>
        await store.Save(id, version, profile, evidence, await Recorder());

    public static bool PossibleDuplicate(Profile a, Profile b) =>
        Matches(a.Name, b.Name) || Matches(a.Identifiers, b.Identifiers) ||
        Matches(a.ProfessionalContacts, b.ProfessionalContacts);

    private static bool Matches(string? a, string? b) => !string.IsNullOrWhiteSpace(a) &&
        string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
