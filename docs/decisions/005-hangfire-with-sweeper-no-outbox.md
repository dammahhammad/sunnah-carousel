# ADR-005: Hangfire with a sweeper, no outbox

## Status
Accepted

## Date
2026-12-21

## Context
The work runs in steps (storyboard, images, rendering, publishing) that are slow and can fail. Each step saves the draft and then queues the next one. If the app stops between the two, the draft is saved but nothing picks it up.

## Decision
Use Hangfire, storing its jobs in the same PostgreSQL server under its own `hangfire` schema. Handlers queue the next job after saving.

A sweeper runs every 15 minutes and re-queues any draft that hasn't moved for 30 minutes. Every handler checks the draft's status first, so an extra job does nothing.

## Alternatives considered

### Transactional outbox
- Pros: the save and the message can't come apart.
- Cons: another table, a dispatcher, and cleanup.
- Rejected: with one draft a day, a delay of up to 45 minutes after a rare crash is fine.

### A message broker
- Rejected: another service to run, for a handful of jobs a day.

## Consequences
- Handlers must stay safe to run twice.
- A new working status must be added to the sweeper, or drafts in it can hang.
- Hangfire manages its own tables; EF migrations don't touch them.
