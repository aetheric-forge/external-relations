# External Relations · Discovery, Outreach Planning and Engagement 0.3.0

See [Outreach Planning](OUTREACH.md) for the workflow, design review and upgrade notes.

Open **Engagements** from Discovery to start an independent record or follow
**Start engagement from this intention** on a subject. See [Engagement](ENGAGEMENT.md)
for the workshop example, authority boundaries, disposal and Campus upgrade.
An engagement can exist before any interaction. Recording an event grants no authority.

## Architecture and ownership

The Campus delegates research to its Federation faculty under the Envoy.
External Relations is an Organization of that faculty. The faculty owns recognition
and governs correction, access and disposal. The deployment descriptor is a resource
projection for the provisioning engine. It gives the office no independent sovereignty.
The host supplies the owning institution and the ExternalRelations.Administrator policy.
Registration and request resolution must use the same faculty instance.
No institution names, tenant IDs, directory memberships or commercial roles belong
in the Discovery domain.

## Subject Reference

An independently existing person or collective may be recognized even when no
Identity, registration, account or authentication scheme exists. A reference records
a local opaque key, owner, office deployment, source, recorder and UTC creation time.
Its key survives every profile revision. It confers no participation, ownership,
affiliation, representation, authority, relationship, contact permission or sales status.
Names, public channels and external identifiers are non-authoritative evidence.
Exact case-insensitive matches suggest review only. They never coalesce keys.

## Subject Profile

A profile expresses the institution's current understanding. Each field may be
unknown. Empty fields clear the current value while earlier snapshots retain it.
A revision carries one explicit basis for the supplied research note, including
the option to record an established fact. Retaining a field does not verify it.
Separate observations should distinguish claims with different bases or sources.
A classification is revisable, including back to unknown. An external collective
is never modeled as a Runtime Organization.

## Discovery capability

An authenticated administrator records a source and note for every change.
The server supplies issuer, recorder and UTC time. Optional observation date,
qualification, Knowledge and Archive locators preserve context without copying
documents or implementing a claim repository. Locators are opaque, unverified
references subject to the original service's access controls. No Post, directory,
membership, identity provisioning or external network operation is part of recognition.
Each observation identifies its Subject and preceding revision. Supersession replaces
the current snapshot, preserving what was originally recorded even after contradiction.
Concurrent stale revisions fail. Review the record again before resubmission.

## Storage and stewardship

MongoDB collection discovery_v1 contains one aggregate per Subject. Its immutable
_id, owner and deployment scope and version predicate guard atomic history appends.
The office creates the owner/deployment/creation index on browse. The first release
loads the small pilot catalogue into server memory and is subject to MongoDB's
single-document size limit. Do not embed evidence files. Use manually supplied,
necessary public professional information only. Before collecting real information
set a review interval and disposal schedule. For authorized erasure, first follow the
[cross-collection review](ENGAGEMENT.md#correction-and-disposal). Quiesce edits,
verify owner, deployment and _id, remove the entire corresponding document including
history under institutional controls, expire backups on schedule and separately
review any referenced resources. Keep disposal audit data free of profile content.
Correction alone does not erase personal information.

## Integration

Clone recursively to initialize the pinned Runtime and primitives. Build with
`dotnet publish Web -c Release`. The Campus host registers the factory under
Federation, supplies the ExternalRelations.Administrator policy and checks
the delivered owner against its independently configured Federation deployment.
Use institution/discovery.yaml and institution/external-relations.bindings.yaml
for managed provisioning. Keep local.bindings.yaml for isolated tests only.
Never share a MongoDB server between deployments using the same resource IDs.

With .NET 10, set MONGOD to the MongoDB 8 server executable or put mongod on PATH.
Run `dotnet test Tests -m:1` here. The fixture creates a temporary loopback-only
instance, seeds a random scoped credential, restarts with authentication enforced,
checks foreign database denial and renders the profile in a fresh service container.
It also verifies a multiparty workshop and renders engagement history after restart.
It discards its own data after the test. No external database is needed.

## Open questions

Who approves fact designations and reviews disputed observations? Which retention
periods apply per jurisdiction? Should Knowledge and Archive references be validated
through inherited capabilities? When should catalogue paging and segmented history
replace the small aggregate? A shared Mongo cluster needs deployment-specific principal
naming before a second instance with these resource IDs can safely be provisioned.

## Campus integration

Use the existing provisioned Federation faculty as owner. If a Campus has no
Federation catalog entry, the optional federation.yaml and federation.bindings.yaml
pair registers the resource-free faculty beneath that Campus. It mirrors the
Administration faculty's containment record. It supplies no second Web factory.
The host must verify the configured Federation deployment independently of the
delivered discovery credentials. Keep activation disabled until the reviewed
revision, provisioning request, deployment and host configuration agree.
