using ExternalRelations;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

public partial class DiscoveryTests
{
    [Fact]
    public async Task WorkshopPreservesParticipationAndCorrectionsAcrossRestart()
    {
        session.Admin = true;
        using var mongo = new LocalMongo();
        await mongo.Initialize();
        string id, a, plan;
        using (var client = mongo.Connect())
        {
            var db = client.GetDatabase(mongo.Database);
            var service = Open(db);
            Task<string> Add(string name, Classification kind = Classification.Person) =>
                service.Save(null, 0, new(name, kind), Initial);
            a = await Add("University A", Classification.Organization);
            var b = await Add("University B", Classification.Organization);
            var researcher = await Add("Independent researcher");
            var professor = await Add("Professor");
            var chair = await Add("Chair");
            var context = new ContextDetails("Workshop", "Joint research", [a, researcher], [], ["gov:unverified"]);
            id = await service.SaveEngagement(null, 0, context);
            async Task<Engagement> Read() => (await service.GetEngagement(id))!;
            var created = await Read();
            Assert.Equal(("faculty", "office", 1), (created.Owner, created.Deployment, created.Version));
            Assert.Empty(created.Current().Origins);
            Assert.Empty(created.Journal);
            Assert.Empty(created.Roster);
            Assert.Empty(created.Outcomes);
            var support = new Support([]);
            await service.SaveInterest(a, 0, null, new("Research"), support);
            plan = await service.SaveIntention(a, 1, null, new("Invite", [], new()), [1], support);
            var next = await service.SaveIntention(a, 2, null, new("Discuss", [], new()), [1], support);
            foreach (var other in new[] { Open(db, "foreign"), Open(db, deployment: "foreign") })
            {
                Assert.Empty(await other.Engagements());
                Assert.Null(await other.GetEngagement(id));
                await Assert.ThrowsAsync<InvalidOperationException>(() => other.SaveEngagement(id, 1, context));
                await Assert.ThrowsAsync<ArgumentException>(() => other.SaveEngagement(null, 0, context));
                var foreign = await other.Save(null, 0, new("Foreign"), Initial);
                await Assert.ThrowsAsync<ArgumentException>(() => other.SaveEngagement(null, 0,
                    context with { Parties = [foreign], Origins = [new(a, plan, 2)] }));
            }
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveEngagement(id, 1, context with { Parties = ["missing"] }));
            foreach (var bad in new Origin[] { new(b, plan, 2), new(a, plan, 3), new(a, "missing", 2) })
                await Assert.ThrowsAsync<ArgumentException>(() => service.SaveEngagement(id, 1, context with { Origins = [bad] }));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SetParticipant(id, 1, new(a), true));
            var prof = await service.SetParticipant(id, 1, new(professor), true);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveEngagement(id, 1, context));
            var staff = await service.SetParticipant(id, 2, new(null, "staff", "faculty"), true);
            var invitation = new Interaction(DateTime.UtcNow.AddDays(-1), "Email", "Inbound invitation",
                [a], [new(prof, a), new(staff, RepresentsInstitution: true)], ["gov:opaque"], "mail", "knowledge:1", "archive:1");
            await Assert.ThrowsAsync<ArgumentException>(() => service.RecordInteraction(id, 3, null,
                invitation with { OccurredUtc = DateTime.UtcNow.AddDays(1) }));
            await Assert.ThrowsAsync<ArgumentException>(() => service.RecordInteraction(id, 3, null,
                invitation with { People = [new("unknown")] }));
            var first = await service.RecordInteraction(id, 3, null, invitation);
            await service.SetParticipant(id, 4, new(professor), false);
            var replacement = await service.SetParticipant(id, 5, new(chair), true);
            await service.SaveEngagement(id, 6, context with
            {
                Parties = [a, researcher, b], Origins = [new(a, plan, 2), new(a, next, 3)]
            });
            var independent = await service.SetParticipant(id, 7, new(researcher), true);
            await Assert.ThrowsAsync<ArgumentException>(() => service.RecordInteraction(id, 8, null,
                invitation with { Parties = [b] }));
            var meeting = await service.RecordInteraction(id, 8, null, new(null, "Meeting", "Scheduling",
                [a, researcher, b], [new(replacement, a), new(independent), new(staff)], []));
            var topic = await service.RecordOutcome(id, 9, null, new("Potential topic", meeting));
            await service.RecordOutcome(id, 10, topic, new("Shared research topic", meeting, "knowledge:topic"));
            await service.RecordOutcome(id, 11, null, new("Schedules incompatible"));
            await service.RecordOutcome(id, 12, null, new("Follow-up invitation", first));
            await Assert.ThrowsAsync<ArgumentException>(() => service.RecordOutcome(id, 13, null, new("Unknown", "foreign")));

            Task Move(int version, LifecycleAction action, string reason = "Review") =>
                service.TransitionEngagement(id, version, action, reason);
            await Assert.ThrowsAsync<ArgumentException>(() => Move(13, LifecycleAction.Resume));
            await Assert.ThrowsAsync<ArgumentException>(() => Move(13, LifecycleAction.Close, " "));
            await Move(13, LifecycleAction.Suspend);
            await service.RecordInteraction(id, 14, null, new(null, "Conversation", "Earlier discussion", [b], [], []));
            Assert.Equal(EngagementState.Suspended, (await Read()).State());
            await Move(15, LifecycleAction.Resume);
            await Move(16, LifecycleAction.Suspend);
            await Move(17, LifecycleAction.Close);
            await Assert.ThrowsAsync<ArgumentException>(() => Move(18, LifecycleAction.Resume));
            await service.RecordInteraction(id, 18, first, invitation with { Summary = "Corrected invitation" });
            Assert.Equal(EngagementState.Closed, (await Read()).State());
            await Move(19, LifecycleAction.Reopen);
            await Move(20, LifecycleAction.Close);
            var saved = await Read();
            Assert.Equal(21, saved.Version);
            Assert.Equal(7, saved.Lifecycle.Length);
            Assert.Equal(2, saved.Current().Origins.Length);
            Assert.False(saved.Members().Single(m => m.Key == prof).Value.Active);
            Assert.True(saved.Journal[0].Value.People[1].RepresentsInstitution);
            Assert.False(saved.Journal[1].Value.People[2].RepresentsInstitution);
            Assert.Equal(new Attendance(prof, a), saved.Journal[0].Value.People[0]);
            Assert.Equal(new Attendance(replacement, a), saved.Journal[1].Value.People[0]);
            Assert.True(saved.Journal[0].Value.OccurredUtc < saved.Journal[0].By.RecordedUtc);
            Assert.Equal(new[] { "Inbound invitation", "Corrected invitation" },
                saved.Journal.Where(x => x.Key == first).Select(x => x.Value.Summary));
            Assert.Equal(4, saved.Outcomes.Length);
            Assert.Equal(2, saved.Outcomes.Count(x => x.Key == topic));
            Assert.Equal("knowledge:topic", saved.Outcomes[1].Value.Knowledge);
            Assert.All(saved.Lifecycle, x => Assert.Equal("recorder", x.By.Identity));
            Assert.Equal(DateTimeKind.Utc, saved.Journal[0].By.RecordedUtc.Kind);
            Assert.All((await service.Find(a))!.CurrentIntentions(), t => Assert.Equal(Stage.Draft, t.Value.State));
        }
        await RenderAfterRestart(mongo, a, engagement: id, intention: plan);
    }

    private static async Task VerifyEngagementPages(HtmlRenderer renderer, string subjectHtml, string subject, string id, string plan)
    {
        Task<string> Render(string? key, string? origin = null) => renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<EngagementWorkspace>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["Id"] = key, ["Subject"] = origin, ["PlanKey"] = plan }))).ToHtmlString());
        Assert.Contains($"/external-relations/engagements/new/{subject}/{plan}", subjectHtml);
        Assert.Contains($"/external-relations/engagements/{id}", subjectHtml);
        Assert.Contains($"/external-relations/engagements/{id}", await Render(null));
        Assert.Contains("checked", await Render("new", subject));
        var html = await Render(id);
        Assert.Contains($"/external-relations/{subject}#plan-{plan}", html);
        foreach (var text in new[] { "Closed", "Professor", "Withdrawn", "Purports to represent", "Inbound invitation",
            "Corrected invitation", "Schedules incompatible", "test-issuer", "unverified", "grant no authority" })
            Assert.Contains(text, html);
    }
}
