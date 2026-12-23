# Engagement · External Relations 0.3.0

## Institutional boundary

External Relations remains an Organization of Federation under the Envoy.
The owning faculty stewards the institution's records within one office deployment.
Discovery recognizes an independent subject. An interest explains institutional
relevance. An intention proposes a direction and desired outcomes. Engagement
records a context for interaction, even if nobody has interacted yet. A commitment
requires explicit acceptance outside this workflow.

Governance alone confers mandates. Administrator access permits record management.
A Ready plan, an active participant, an asserted representative, an Open record
and a mandate locator each supply **no authority**. A recorder need not have attended.
An interaction or observation establishes no partnership, enduring relationship,
affiliation, power to bind another party or obligation. There is no dispatch,
evidence retrieval, document copying, directory provisioning or external lookup.

A future action requiring delegated authority must ask Governance to resolve
the reference against the owning institution, actor and issuer, proposed action,
scope and effective time, including expiry and revocation. Governance must decide
whether delegation applies. An unresolved reference cannot authorize action.
Keep any eventual decision separate from the historical assertion. This release
has no mandate validation, approval, issuance, delegation or revocation operation.

## Record a workshop

1. Recognize University A and the independent researcher in Discovery. Recognize
   the professor and chair as people. Use necessary public professional data only.
2. From Discovery choose **Engagements** and **New engagement** for an unsolicited
   invitation. Alternatively use **Start engagement from this intention** to
   preselect its subject and current intention revision. Select additional origins
   as needed. The reference retains subject, intention key and exact revision.
   Selecting an origin does not update the plan or require readiness.
3. Enter a workshop title, purpose and at least one external party. Add University A
   and the researcher. Keep mandates as opaque references, one per line.
   Save each section before moving to another. Successful writes reload the record.
4. Add the professor and researcher as participants. Add institutional participants
   by their existing issuer and subject identifier. These pairs follow the recorder
   convention and are manually supplied, without directory verification. The office
   creates no identities. The institution is implicit in the engagement scope.
5. Record the inbound email with its actual parties. Choose the professor and
   select University A as the asserted representation for that event. Leave the
   occurrence blank if unknown, otherwise enter past UTC. The service independently
   attributes recording time and actor. An event may have no identified individuals.
6. Withdraw the professor, add the chair and revise the parties to include
   University B. Record a meeting with a different subset and a conversation with
   B alone. Inspect the original email. Withdrawal preserves the professor's
   participation and asserted role. A person may attend personally or claim to
   represent one participating party or the owning institution per event.
7. Record a possible research topic, conflicting schedules and a follow-up
   invitation separately. Link each observation to the whole engagement or an
   interaction. The link displays the interaction revision current when the
   observation was saved. Correct errors by appending revisions. Earlier versions
   remain visible, including their source and opaque Knowledge and Archive locators.
8. Search by title, purpose or current party and filter by state. Subject pages
   include historical engagement links. Origin links lead to the plan and its history.

Creation opens a record. Suspend an Open record, resume a Suspended record,
or close either. Only **Reopen** returns Closed to Open. Supply a reason for
each change. Every transition retains the authenticated recorder, issuer and UTC
time. Record maintenance remains available in every state, including corrections
and late reports involving withdrawn people or former parties. Roster changes
describe records only. No state change follows from a journal entry. Unknown
occurrence times preclude proving attendance from roster dates.

## Persistence and limits

The existing Discovery resource and database-scoped readWrite credential serve
both collections. The first engagement write creates the owner/deployment index
on `engagement_v1`. Discovery and planning remain in `discovery_v1` without
schema changes. One opaque engagement key identifies one document. Context,
membership, lifecycle, journal and outcome histories share a monotonic version.
Updates match owner, office deployment, key and expected version and atomically
append and increment. Reload after a conflict and review intervening edits.

Stable membership keys refer to immutable person or issuer/subject references.
Each interaction revision stores its own party keys, attendees and assertions.
Display names resolve from current Discovery profiles. They are unsuitable as
proof of historical names. Review Discovery observations and pinned plan evidence
for historical interpretation. Cross-document checks run before writes. They
cannot serialize concurrent administrative deletion. Reverse navigation reads
scoped records without maintaining duplicate indexes of relationships in subjects.

The pilot loads scoped catalogues into memory and stores complete histories
within MongoDB's 16 MiB document limit. Monitor BSON sizes, browse latency and
revision conflicts. Stop intake before exhausting capacity and plan paging,
segmented history and tested migration before increasing volume. Never truncate
history automatically or embed evidence files.

## Correction and disposal

Profile corrections change displayed labels. Review disputed classifications,
participant links and representation manually. Correct a misidentified attendee
by recording the right participant and revising the interaction. Withdraw the
incorrect roster entry. Corrections preserve originals and cannot serve as erasure.

Before collecting personal data establish retention periods and responsible
reviewers. No automated erasure or cascade is provided. For a disposal request:

1. Quiesce writers and verify the owner, office, subject and institutional decision.
   Check holds and the interests of other parties before deleting anything.
2. Inventory all scoped engagement revisions, including former parties, origins,
   roster keys, attendance and representation. Review **all** free text, identity
   pairs, locators, reasons and evidence for indirect identifiers, even in unlinked
   records. Subject-page links alone cannot find these.
3. Resolve affected histories under institutional controls before removing the
   Discovery document. Dispose of entire affected aggregates when authorized.
   If multiparty retention conflicts or selective redaction is needed, restrict
   access and escalate for an approved, tested procedure. Do not delete the
   subject alone or silently rewrite shared history.
4. Review linked resources separately, verify no unmanaged personal data or
   dangling references remain, and retain only minimal disposal audit information.
   Expire backup copies on schedule and reapply disposals before restored data
   becomes available. Resume writes only after verification.

Back up both collections at a common consistent point. Restore together in an
isolated environment. Check owner and deployment, credential isolation, indexes,
subject and intention references, membership keys, journal links and latest
versions before allowing access. Retention periods, selective disposal policy,
identity verification and the threshold for splitting histories remain open.

## Campus upgrade from 0.2.0

1. Review and publish the module revision with its existing Runtime and primitives
   pins. With recursive submodules and .NET 10, run `dotnet test Tests -c Release -m:1`
   with MongoDB 8 on PATH or MONGOD set. Independently run `dotnet publish Web -c Release`.
2. In a separate reviewed Campus change, pin the module gitlink and manifest to
   the published revision. Use the 0.3.0 discovery descriptor and managed
   external-relations bindings. Preserve the Federation owner, Envoy hierarchy,
   organization ID, office deployment, database, resource and scoped user.
   Keep local bindings out of Campus. No backfill or new principal is required.
3. Build in Campus with
   `python3 scripts/build-institution-modules.py --module external-relations`.
   Verify the independently configured expected owner and database, existing
   Administrator policy, plugin routes and Interactive Server support. Keep
   activation disabled until provisioning and host configuration agree.
4. Back up before rollout. In staging verify prior profiles and plans, create a
   synthetic engagement, restart, review history and verify foreign scope denial.
   Schedule activation separately. For rollback stop writers and restore matching
   0.2.0 module and host pins. Preserve the new collection under stewardship.
   Older code cannot review its references, so suspend erasure until both
   collections can be reviewed together.
