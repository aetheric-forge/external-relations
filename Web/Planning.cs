using MongoDB.Driver;

namespace ExternalRelations;

public enum InterestState { Active, Archived }
public enum Stage { Draft, Ready, Deferred, Withdrawn }
public sealed record Interest(string Title, string Description = "", string Rationale = "",
    InterestState State = InterestState.Active);
public sealed record Plan(string Approach = "", string Participants = "", string Channels = "",
    string Preparation = "", string Constraints = "", string Questions = "", string NextSteps = "");
public sealed record Intention(string Purpose, string[] Objectives, Plan Plan, Stage State = Stage.Draft)
{
    public IEnumerable<string> Missing()
    {
        if (!Objectives.Any(o => !string.IsNullOrWhiteSpace(o))) yield return "desired outcome";
        if (string.IsNullOrWhiteSpace(Plan.Approach)) yield return "approach";
        if (string.IsNullOrWhiteSpace(Plan.NextSteps)) yield return "next step";
    }

    public static bool Allows(Stage? from, Stage to) => from switch
    {
        null => to == Stage.Draft,
        Stage.Draft => Enum.IsDefined(to),
        Stage.Ready => to is Stage.Draft or Stage.Deferred or Stage.Withdrawn,
        Stage.Deferred => to is Stage.Draft or Stage.Withdrawn,
        _ => false
    };
}

public sealed record Support(string[] Observations, string Knowledge = "", string Archive = "", string Context = "");
public sealed record Revision<T>(string Key, int Number, Attribution By, Support Support, T Value, int[] Interests);
public sealed partial record Record
{
    public int PlanningVersion { get; init; }
    public Revision<Interest>[] Interests { get => field ?? []; init; }
    public Revision<Intention>[] Intentions { get => field ?? []; init; }

    public IEnumerable<Revision<Interest>> CurrentInterests() => Interests.Reverse().DistinctBy(x => x.Key);
    public IEnumerable<Revision<Intention>> CurrentIntentions() => Intentions.Reverse().DistinctBy(x => x.Key);
}

internal sealed partial class Catalogue
{
    public async Task Append(Record record, UpdateDefinition<Record> update)
    {
        var f = Builders<Record>.Filter;
        var version = f.Eq(x => x.PlanningVersion, record.PlanningVersion);
        if (record.PlanningVersion == 0) version |= f.Exists(x => x.PlanningVersion, false);
        var result = await records.UpdateOneAsync(Match(record.Id) & version & f.Eq(x => x.Version, record.Version),
            update.Inc(x => x.PlanningVersion, 1));
        if (result.MatchedCount != 1) throw Discovery.Stale();
    }
}

public sealed partial class Discovery
{
    internal static InvalidOperationException Stale() => new("Subject unavailable or changed. Reload before saving.");

    private async Task<Record> ForPlanning(string id, int version, Support support)
    {
        var record = await store.Find(id);
        if (record == null || record.PlanningVersion != version) throw Stale();
        if (support.Observations.Except(record.History.Select(x => x.Key)).Any())
            throw new ArgumentException("Select observations from this subject.");
        return record;
    }

    public async Task<string> SaveInterest(string id, int version, string? key, Interest value, Support support)
    {
        var by = await Recorder();
        var record = await ForPlanning(id, version, support);
        if (key != null && !record.Interests.Any(x => x.Key == key)) throw Stale();
        if (string.IsNullOrWhiteSpace(value.Title) || !Enum.IsDefined(value.State))
            throw new ArgumentException("Supply an interest title and valid state.");
        var revision = new Revision<Interest>(key ?? Guid.NewGuid().ToString("N"), version + 1, by, support, value, []);
        await store.Append(record, Builders<Record>.Update.Push(x => x.Interests, revision));
        return revision.Key;
    }

    public async Task<string> SaveIntention(string id, int version, string? key, Intention value,
        int[] interests, Support support)
    {
        var by = await Recorder();
        var record = await ForPlanning(id, version, support);
        var prior = record.Intentions.LastOrDefault(x => x.Key == key);
        if (key != null && prior == null) throw Stale();
        if (!Intention.Allows(prior?.Value.State, value.State))
            throw new ArgumentException("Invalid outreach transition.");
        if (prior != null && (prior.Value.State != Stage.Draft || value.State != Stage.Draft))
        {
            // Transitions attest to the saved plan. Reopen before changing its contents.
            value = prior.Value with { State = value.State };
            interests = prior.Interests;
            support = prior.Support;
        }
        if (string.IsNullOrWhiteSpace(value.Purpose) || interests.Length == 0 ||
            interests.Except(record.Interests.Select(x => x.Number)).Any())
            throw new ArgumentException("Supply a purpose and select an interest for this subject.");
        if (value.State == Stage.Ready && value.Missing().Any())
            throw new ArgumentException("Complete the outcome, approach and next step before marking ready.");
        var revision = new Revision<Intention>(key ?? Guid.NewGuid().ToString("N"), version + 1, by,
            support, value, interests.Distinct().ToArray());
        await store.Append(record, Builders<Record>.Update.Push(x => x.Intentions, revision));
        return revision.Key;
    }
}
