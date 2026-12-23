# Iteration II design review

Campus has deployed External Relations 0.2.0, including Iteration II Outreach Planning (44f489d). The deployed contract exposes a Federation organization,
two protected routes, one owned discovery resource and scoped Mongo credentials.
There is no separate planning store, representative directory binding or evidence
resolver. Preserve the Envoy's authority and the existing administrator policy.
Use issuer and subject from the authenticated session, with the creator responsible
and each editor separately attributed. Keep Library and Archive locators opaque.
Do not imply a successful lookup or copy artifacts.

Discovery versions correspond to observations. Give planning a separate sequence,
append revisions inside the same subject document and retain observation keys and
interest revision numbers. This keeps erasure and referential checks local and
avoids requiring multi-document transactions. Old documents have no planning fields.
The pilot remains subject to the document size and catalogue memory limits.

Parallel You (concepts/intention, concepts/commitment and specs/planning) separates
personal direction from accepted obligation and revises possible actions under
uncertainty. Desired outcomes, constraints and revision metadata might eventually
share value types. Personal capacity, attention and commitments remain personal.
Institutional purpose, evidence, responsibility and authority remain with Federation.
Neither a proposed representative nor preparation grants a mandate.

## Using the office

Filter Discovery by name and planning state, then open a subject. Add one active
interest per institutional reason. A title suffices initially. Describe why the
subject matters and select the observations that support that interpretation.
Archive or reactivate the interest independently of any proposals.

Choose Plan outreach, select any additional interests, enter a purpose and save a
draft. For example, explore a joint workshop, list identifying the right department
as an outcome, and review the public syllabus as a next step. Record prospective
participants, candidate channels and uncertainty only as necessary. Avoid private
details. Review the evidence and revision history before relying on older material.
Edits preserve selected revisions until explicitly changed. A changed subject name
does not rewrite a cited observation.

An intention owns its outcomes and plan. Each save appends a complete revision
with UTC time, issuer and actor. Only Draft accepts edits. Mark a saved draft
Ready once it has an outcome, approach and next step. Draft and Ready may be
deferred. Return Ready or Deferred to Draft to revise. Any nonterminal state can
be withdrawn permanently. Readiness records preparation only. Sending, approval,
relationships, commitments and directory provisioning remain outside the module.

## Release and stewardship

Publish the module commit before the dependent Campus gitlink and manifest pin.
Build with `python3 scripts/build-institution-modules.py --module external-relations`
in Campus. Keep the same database, resource, owner, deployment and scoped user.
No backfill is needed. Drain older readers before writing new fields because the
original serializer may reject them. Back up before rollout and test restoration
with a compatible reader. Apply Discovery retention and erasure to the entire
document including all plan revisions. Defer automated evidence resolution and
responsibility transfer until the institution defines access and delegation.
When should an amended observation trigger explicit reconsideration of readiness?
What history volume warrants splitting storage?
