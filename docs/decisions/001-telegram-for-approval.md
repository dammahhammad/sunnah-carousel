# ADR-001: Use Telegram, with polling, for approval

## Status
Accepted

## Date
2026-12-25

## Context
Every carousel needs a human decision: approve, reject, or ask for changes in free text. The first design used the WhatsApp Cloud API. The approver asked for something cheaper and easier to set up.

The channel has to show every slide clearly, offer buttons, and accept free text.

## Decision
Use a Telegram bot. The app fetches updates by long polling (`getUpdates`). Only one configured Telegram user ID is listened to.

## Alternatives considered

### WhatsApp Cloud API
- Pros: the approver already uses it.
- Cons: needs a Meta business app and an approved template, charges for template messages, shows only one image per template, and limits free-text replies to a 24-hour window. It also needs a public webhook with signature checks.
- Rejected: too much setup and upkeep for one approver.

### Email
- Pros: nothing to install.
- Cons: buttons have to be links, and mail scanners open links in advance, which could approve a post nobody looked at. Reading change requests out of replies is messy.
- Rejected: accidental approval is the one failure this step exists to prevent.

### Telegram with a webhook
- Pros: works with several instances.
- Cons: needs a public URL and a secret-token check.
- Rejected for now: one instance is enough.

## Consequences
- It's free, and the app can run anywhere with outbound internet access.
- Only one copy of the app can run per bot token; Telegram refuses a second poller.
- Telegram compresses albums, so the preview is slightly softer than the posted image.
- Another channel can be added by implementing `IApprovalChannel` and producing `ProcessApprovalReplyCommand`.
