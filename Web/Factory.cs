using AethericForge.Runtime.Abstractions.Interfaces.Institutions;
using AethericForge.Runtime.Abstractions.Interfaces.Institutions.Plugins;
using AethericForge.Runtime.Institutions.Abstractions.Builders;
using AethericForge.Runtime.Institutions.Abstractions.Models;
using AethericForge.Runtime.Institutions.Abstractions.Primitives;
using Forge.Primitives.MongoDb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

[assembly: InstitutionPluginPackage(typeof(ExternalRelations.Package))]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]

namespace ExternalRelations;

public sealed class Package : IInstitutionPluginPackage
{
    public IReadOnlyCollection<IInstitutionFactory> GetFactories() => [];
    public IReadOnlyCollection<IOrganizationFactory> GetOrganizationFactories() => [new Factory()];
}

internal sealed record Context(IInstitution Owner, IInstitutionTemplate Template, IServiceProvider Services)
    : IOrganizationContext;
internal sealed record Office(IOrganizationContext Context, Catalogue Catalogue) : IOrganization;

public sealed class Factory : IOrganizationFactory
{
    public string OrganizationId => "external-relations";
    public IInstitutionTemplate Template { get; } = InstitutionTemplateBuilder.Create()
        .WithDescriptor("External Relations", new Version(0, 3, 0), "Institutional research, outreach planning and engagement.")
        .AddResource(new ResourceDefinition("Discovery", "knowledge", "Subject references, observations, outreach planning and engagement."))
        .Build();
    public IInstitutionManifest Manifest => Template.Descriptor;

    public IOrganization Create(IInstitution owner, IServiceProvider services) =>
        new Office(new Context(owner ?? throw new ArgumentNullException(nameof(owner)), Template, services),
            services.GetRequiredService<Catalogue>());

    public void ConfigureWebServices(IServiceCollection services, IConfiguration configuration,
        Func<IServiceProvider, IInstitution?> parent)
    {
        var section = configuration.GetRequiredSection("ExternalRelations");
        string Required(string key) => !string.IsNullOrWhiteSpace(section[key]) ? section[key]! :
            throw new InvalidOperationException($"Missing ExternalRelations:{key}");
        var owner = Required("OwnerDeploymentId");
        var deployment = Required("DeploymentId");
        const string policy = "ExternalRelations.Administrator";
        var mongo = section.GetRequiredSection("MongoDb").Get<MongoOptions>()!;
        if (owner != Required("ExpectedOwnerDeploymentId") || owner == deployment ||
            string.IsNullOrWhiteSpace(mongo.Host) || mongo.Host.IndexOfAny(['/', '@', '?', ',']) >= 0 ||
            mongo.Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(mongo.Password) ||
            mongo.Username != "external-relations-discovery" || mongo.DatabaseName != Required("ExpectedDatabase"))
            throw new InvalidOperationException("Invalid Discovery ownership or scoped MongoDB binding.");
        services.AddKeyedSingleton<IMongoClient>(OrganizationId, (_, _) => new MongoClient(mongo.ToConnectionString()));
        services.AddSingleton(sp => new Catalogue(sp.GetRequiredKeyedService<IMongoClient>(OrganizationId)
            .GetDatabase(mongo.DatabaseName), owner, deployment));
        services.AddScoped(sp =>
        {
            var office = parent(sp)?.ResolveOrganization<Office>(OrganizationId)
                ?? throw new InvalidOperationException("Discovery requires an owning faculty.");
            return new Discovery(office.Catalogue, sp.GetRequiredService<AuthenticationStateProvider>(),
                sp.GetRequiredService<IAuthorizationService>(), policy);
        });
    }
}
