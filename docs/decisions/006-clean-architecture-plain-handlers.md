# ADR-006: Clean Architecture with plain handlers

## Status
Accepted

## Date
2026-12-21

## Context
The system depends on seven outside tools and services, and any of them may be replaced. The rules that matter (exact hadith text, valid status changes, no double posting) should be testable without them.

## Decision
Four projects, with dependencies pointing inwards: `Domain ← Application ← Infrastructure ← Api`. Each outside service sits behind an interface in `Application/Abstractions`. Use cases are plain classes with a `HandleAsync` method, registered directly.

Left out on purpose:

| Left out | Why |
|---|---|
| MediatR | One caller per handler; a direct call is easier to follow |
| AutoMapper | The few mappings are short, and some must fail on bad input |
| Domain events | Each handler queues exactly one next step |
| Vendor SDKs for Gemini, Telegram and Buffer | A few HTTP calls each |
| A custom clock interface | .NET has `TimeProvider` |
| Architecture tests | Project references already block dependencies in the wrong direction |

## Alternatives considered

### A single project
- Pros: fewer files.
- Rejected: the brief asked for these layers, and nothing would stop vendor details from reaching the domain.

## Consequences
- Replacing a vendor means writing one adapter.
- R2 is the exception on SDKs: it uses the AWS S3 one, because request signing isn't worth writing by hand.
- Value objects have private constructors, so storing one as JSON needs a small DTO that goes back through `Create()`.
