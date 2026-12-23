using MongoDB.Driver;

namespace ExternalRelations;

public enum EngagementState { Open, Suspended, Closed }
public enum LifecycleAction { Suspend, Resume, Close, Reopen }
public sealed record Origin(string Subject, string Intention, int Revision);
public sealed record ContextDetails(string Title, string Purpose, string[] Parties, Origin[] Origins, string[] Mandates);
public sealed record Participant(string? Person, string? Identity = null, string? Issuer = null);
public sealed record Attendance(string ParticipantKey, string? Represents = null, bool RepresentsInstitution = false);
public sealed record Interaction(DateTime? OccurredUtc, string Medium, string Summary, string[] Parties,
    Attendance[] People, string[] Mandates, string Source = "", string Knowledge = "", string Archive = "");
public sealed record Outcome(string Observation, string? InteractionKey = null, string Knowledge = "", string Archive = "");
public sealed record Transition(EngagementState State, string Reason);
public sealed record Membership(Participant Participant, bool Active);
public sealed record Entry<T>(string Key, int Version, Attribution By, T Value);
public sealed record Engagement(string Id, string Owner, string Deployment, int Version,
    Entry<ContextDetails>[] Details, Entry<Membership>[] Roster, Entry<Transition>[] Lifecycle,
    Entry<Interaction>[] Journal, Entry<Outcome>[] Outcomes)
{
    public ContextDetails Current() => Details[^1].Value;
    public EngagementState State() => Lifecycle[^1].Value.State;
    public IEnumerable<Entry<Membership>> Members() => Roster.Reverse().DistinctBy(x => x.Key);
    public bool References(string subject) =>
        Details.Any(d => d.Value.Parties.Contains(subject) || d.Value.Origins.Any(o => o.Subject == subject))
        || Roster.Any(m => m.Value.Participant.Person == subject);

    public EngagementState? Next(LifecycleAction action) => (State(), action) switch
    {
        (EngagementState.Open, LifecycleAction.Suspend) => EngagementState.Suspended,
        (EngagementState.Suspended, LifecycleAction.Resume) => EngagementState.Open,
        (EngagementState.Open or EngagementState.Suspended, LifecycleAction.Close) => EngagementState.Closed,
        (EngagementState.Closed, LifecycleAction.Reopen) => EngagementState.Open,
        _ => null
    };
}

internal sealed partial class Catalogue
{
    private readonly IMongoCollection<Engagement> engagements = database.GetCollection<Engagement>("engagement_v1");
    private readonly FilterDefinition<Engagement> engagementScope = Builders<Engagement>.Filter.Where(
        x => x.Owner == owner && x.Deployment == deployment);

    public async Task<List<Engagement>> Engagements()
    {
        return await engagements.Find(engagementScope).ToListAsync();
    }

    private FilterDefinition<Engagement> MatchEngagement(string id) =>
        engagementScope & Builders<Engagement>.Filter.Eq(x => x.Id, id);

    public Task<Engagement> EngagementById(string id) => engagements.Find(MatchEngagement(id)).SingleOrDefaultAsync();

    public async Task Create(string id, Entry<ContextDetails> details)
    {
        await engagements.Indexes.CreateOneAsync(new CreateIndexModel<Engagement>(Builders<Engagement>.IndexKeys
            .Ascending(x => x.Owner).Ascending(x => x.Deployment)));
        await engagements.InsertOneAsync(
            new(id, owner, deployment, 1, [details], [], [new(id, 1, details.By, new(EngagementState.Open, "Created"))], [], []));
    }

    public async Task Append(Engagement prior, UpdateDefinition<Engagement> update)
    {
        var result = await engagements.UpdateOneAsync(MatchEngagement(prior.Id)
            & Builders<Engagement>.Filter.Eq(x => x.Version, prior.Version), update.Inc(x => x.Version, 1));
        if (result.MatchedCount != 1) throw Discovery.EngagementChanged();
    }
}

public sealed partial class Discovery
{
    internal static InvalidOperationException EngagementChanged() =>
        new("Engagement unavailable or changed. Reload before saving.");

    private static string NewKey() => Guid.NewGuid().ToString("N");
    private static bool Blank(string? s) => string.IsNullOrWhiteSpace(s);

    public async Task<List<Engagement>> Engagements()
    {
        await Recorder();
        return await store.Engagements();
    }

    public async Task<Engagement?> GetEngagement(string id)
    {
        await Recorder();
        return await store.EngagementById(id);
    }

    private async Task<Engagement> Prior(string id, int version)
    {
        var e = await store.EngagementById(id);
        return e?.Version == version ? e : throw EngagementChanged();
    }

    private async Task<Record> Subject(string id) =>
        await store.Find(id) ?? throw new ArgumentException("Subject unavailable in this office.");

    public async Task<string> SaveEngagement(string? id, int version, ContextDetails details)
    {
        var by = await Recorder();
        var prior = id == null ? null : await Prior(id, version);
        if (id == null && version != 0) throw EngagementChanged();
        if (Blank(details.Title) || Blank(details.Purpose) || details.Parties.Length == 0 ||
            details.Parties.Distinct().Count() != details.Parties.Length || details.Mandates.Any(Blank))
            throw new ArgumentException("Supply title, purpose, distinct parties and nonempty references.");
        foreach (var party in details.Parties) await Subject(party);
        foreach (var origin in details.Origins)
            if (!(await Subject(origin.Subject)).Intentions.Any(t => t.Key == origin.Intention && t.Number == origin.Revision))
                throw new ArgumentException("Select an existing intention revision for its subject.");
        id ??= NewKey();
        var entry = new Entry<ContextDetails>(id, version + 1, by, details);
        if (prior == null) await store.Create(id, entry);
        else await store.Append(prior, Builders<Engagement>.Update.Push(x => x.Details, entry));
        return id;
    }

    public async Task TransitionEngagement(string id, int version, LifecycleAction action, string reason)
    {
        var by = await Recorder();
        var e = await Prior(id, version);
        if (e.Next(action) is not {} next || Blank(reason)) throw new ArgumentException("Choose a valid transition and give a reason.");
        var entry = new Entry<Transition>(NewKey(), version + 1, by, new(next, reason));
        await store.Append(e, Builders<Engagement>.Update.Push(x => x.Lifecycle, entry));
    }

    public async Task<string> SetParticipant(string id, int version, Participant participant, bool active)
    {
        var by = await Recorder();
        var e = await Prior(id, version);
        var existing = e.Members().SingleOrDefault(m => m.Value.Participant == participant);
        if ((existing?.Value.Active ?? false) == active) throw new ArgumentException("Invalid roster change.");
        if (active && participant.Person is {} person)
        {
            if (participant.Identity != null || participant.Issuer != null ||
                (await Subject(person)).Current.Kind != Classification.Person)
                throw new ArgumentException("Select a Discovery person.");
        }
        else if (active && (Blank(participant.Identity) || Blank(participant.Issuer)))
            throw new ArgumentException("Supply an institutional identity and issuer.");
        var entry = new Entry<Membership>(existing?.Key ?? NewKey(), version + 1, by, new(participant, active));
        await store.Append(e, Builders<Engagement>.Update.Push(x => x.Roster, entry));
        return entry.Key;
    }

    public async Task<string> RecordInteraction(string id, int version, string? key, Interaction value)
    {
        var by = await Recorder();
        var e = await Prior(id, version);
        if (key != null && !e.Journal.Any(x => x.Key == key)) throw EngagementChanged();
        if (Blank(value.Medium) || Blank(value.Summary) || value.Parties.Length == 0 || value.Mandates.Any(Blank)
            || value.OccurredUtc is { Kind: not DateTimeKind.Utc } || value.OccurredUtc > by.RecordedUtc
            || value.Parties.Except(e.Details.SelectMany(d => d.Value.Parties)).Any()
            || value.People.DistinctBy(p => p.ParticipantKey).Count() != value.People.Length)
            throw new ArgumentException("Check medium, summary, parties, attendees, references and past UTC occurrence.");
        foreach (var party in value.Parties) await Subject(party);
        // Historical reports can include withdrawn individuals and former parties.
        foreach (var person in value.People)
        {
            var member = e.Roster.FirstOrDefault(m => m.Key == person.ParticipantKey)
                ?? throw new ArgumentException("Unknown participant.");
            if (member.Value.Participant.Person is {} subject) await Subject(subject);
            if (person.Represents != null && (person.RepresentsInstitution || !value.Parties.Contains(person.Represents)))
                throw new ArgumentException("Include the represented party in this interaction.");
        }
        var entry = new Entry<Interaction>(key ?? NewKey(), version + 1, by, value);
        await store.Append(e, Builders<Engagement>.Update.Push(x => x.Journal, entry));
        return entry.Key;
    }

    public async Task<string> RecordOutcome(string id, int version, string? key, Outcome value)
    {
        var by = await Recorder();
        var e = await Prior(id, version);
        if (key != null && !e.Outcomes.Any(x => x.Key == key)) throw EngagementChanged();
        if (Blank(value.Observation) || value.InteractionKey != null && !e.Journal.Any(j => j.Key == value.InteractionKey))
            throw new ArgumentException("Describe an observation and check its interaction.");
        var entry = new Entry<Outcome>(key ?? NewKey(), version + 1, by, value);
        await store.Append(e, Builders<Engagement>.Update.Push(x => x.Outcomes, entry));
        return entry.Key;
    }
}
