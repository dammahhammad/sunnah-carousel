# ADR-003: Publish at most once

## Status
Accepted

## Date
2026-12-25

## Context
Buffer's `createPost` has no idempotency key. If a call times out, the post may or may not exist, and calling again could put the same carousel on Instagram twice. Hangfire retries failed jobs, and the usual HTTP resilience handlers retry too.

## Decision
Prefer a missed post over a double one.

- Save `PublishRequestedAt` before calling `createPost`. A later run that finds it set, with no post ID, fails the draft and asks the approver to check Buffer.
- The adapter says which kind of failure happened:
  - `Publish.NotCreated`: Buffer rejected the request, or it was never sent. The marker is cleared and the job retries.
  - `Publish.OutcomeUnknown`: timeout, 5xx, or an unreadable answer. The draft fails.
- The HTTP client for `createPost` has a timeout and a circuit breaker but no retry. Image uploads are safe to repeat, so they do retry.

## Alternatives considered

### Retry and accept rare duplicates
- Pros: no manual step.
- Rejected: a duplicate is public, and a missed day is not.

### Look the post up in Buffer before retrying
- Pros: could resolve most unknown outcomes automatically.
- Cons: needs a dependable way to match a draft to a post, and a new post may not show up straight away.
- Not pursued: worth revisiting if unknown outcomes turn out to be common.

## Consequences
- Now and then the approver has to check Buffer and post by hand.
- Any new failure path in the adapter must be sorted into one of the two kinds. When in doubt, it is `OutcomeUnknown`.
