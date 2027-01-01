# Spec: Hadith carousel automation, V1

This describes what the system does now. Change it in the same commit as the behaviour.

## Objective

Publish one authentic hadith a day as an Instagram carousel, with a few seconds of human effort: accept a hadith, look at the preview, then approve it, reject it, or reply with changes.

The user is one person, the approver, who runs the system and owns the Instagram account.

## Guarantees

These matter more than any feature. Tests cover all five, except that the unique indexes in the fourth have not been tested against a real database.

1. **The hadith is word for word.** The hadith slides, joined together, equal the source text exactly (whitespace aside). The LLM has no field to write it in, and the draft throws if the texts differ.
2. **Nothing is posted without approval** of the revision that will be posted. Buttons on an older preview are refused.
3. **Nothing is posted twice.** When it can't be known whether a post was created, the draft fails and the approver is asked to check Buffer.
4. **One draft per day, and no hadith repeats.** Unique database indexes enforce both. A hadith the approver rejected is remembered on its draft and never offered again.
5. **Nothing is generated for a hadith the approver hasn't accepted.** Gemini isn't called before that.

## Behaviour

### Daily run

1. At `Carousel:Cron` in `Carousel:TimeZone`, the `daily-carousel` job looks for today's draft. If one exists, it stops.
2. It takes a random hadith from a random collection in `SunnahSource:Collections` (all 18 on sunnahsource.org), up to `MaxHadithAttempts` (10) times. It skips a hadith that:
   - was used or rejected before;
   - has a grade other than sahih or hasan (ungraded ones pass);
   - doesn't fit the slides.

   If none fits, it sends a notice and there is no carousel that day. If sunnahsource.org itself fails or refuses the key, the job is retried, then the approver is told why.
3. Telegram gets the hadith as text, word for word, with its source, grade, length and number of slides, and two buttons:
   - **Use this hadith:** the carousel is made, from step 4 on.
   - **Reject:** another hadith is picked and sent for the same day, as often as needed. If none can be found, the draft fails and the approver is told.

   Without an answer, nothing is made or posted for that day. The buttons keep working on later days.
4. Gemini writes the hook, reflection, call to action, caption, and a scene and alt text for each slide.
5. A Gemini image model draws the backgrounds, Playwright renders the slides, and both are stored in R2. Progress is saved, so a retry only redoes what is missing.
   Google is asked to log both Gemini steps (`store: true`), so the requests can be read in AI Studio. That only works with billing turned on.
6. Telegram gets the slides as an album, then the caption with Approve and Reject buttons.

### Slides

| Slide | Content |
|---|---|
| Hook | One line from the LLM |
| Hadith (1 or 2) | Narrator line if there is one, the source text, the citation |
| Reflection | LLM text |
| Source | Citation, call to action, link |

A hadith of up to 450 characters goes on one slide. A longer one is split in two at a sentence end, with at most 550 characters on each. If that isn't possible, another hadith is picked.

### Reply

Only `Telegram:ApproverUserId` is listened to. Each Telegram update is processed once.

| Reply | Result |
|---|---|
| Use this hadith | The carousel is made |
| Reject, on a hadith | Another hadith is sent |
| Approve | Publishing starts |
| Reject, on a preview | The draft ends; nothing is posted that day |
| Text in reply to a hadith still waiting for an answer | Nothing changes; a message points to the buttons |
| Any other text | Taken as change requests. The storyboard is revised, only changed slides are regenerated, and a new preview is sent |
| A button on an old or already decided hadith or preview | Nothing changes; a message says why |

### Publish

Slides are uploaded to Buffer, then one `createPost` call adds the carousel to the Buffer queue (`Buffer:Mode`). The attempt is recorded before the call:

| Buffer's answer | Result |
|---|---|
| Success | `Published`, and a notice |
| Definitely not created | Retried by the job |
| Unknown (timeout, 5xx, unreadable) | `Failed`, and a notice asking for a manual check |

### Web pages and API

Everything needs a sign-in through Auth0, on every machine, except `/health/live`, `/health/ready` and `/logout`. An address added later needs one too, unless it is marked open. Signed-out requests are sent to Auth0's page and come back to the address they asked for. `/` leads to `/hangfire`.

The app doesn't check who signed in: every account in the Auth0 tenant gets in. Access therefore depends on sign-up, including social logins, staying closed in Auth0 ([setup](../README.md#login)).

A sign-in lasts 14 days, renewed with use, and survives closing the browser. Removing a user in Auth0 doesn't end a session they already have. `/logout` ends both the app's session and Auth0's.

`GET /drafts` and `GET /drafts/{id}` show drafts. `POST /drafts/today` queues the same job as the daily schedule, or returns 409 if today already has a draft. A failed or rejected draft counts, so a day can't be restarted this way.

There is no endpoint to accept a hadith, approve or publish: that only happens in Telegram.

### Status changes

```
PendingHadithApproval → Drafting | HadithRejected | Failed
HadithRejected        → PendingHadithApproval | Failed
Drafting              → GeneratingAssets | Failed
GeneratingAssets      → PendingApproval  | Failed
PendingApproval       → Approved | Rejected | RevisionRequested
RevisionRequested     → GeneratingAssets | Failed
Approved              → Publishing
Publishing            → Published | Failed
```

A draft starts in `PendingHadithApproval`. `HadithRejected` means a replacement is being picked.

`Published`, `Rejected` and `Failed` are final. Any other change throws.

### Recovery

- Jobs only run when `AppMode` is `Production`; the default is `Development`. While they are off, the app still listens to Telegram, and anything queued waits. When jobs are turned on, a missed daily run starts at once and unfinished jobs continue.
- Failed jobs are retried by Hangfire. When retries run out, the draft fails and the approver is told.
- Every 15 minutes, a sweeper resumes drafts that haven't moved for 30 minutes. Drafts waiting for the approver are left alone, unless the hadith never reached Telegram.

## Testing strategy

- **Domain tests:** the status table, the hadith split, value object limits.
- **Application tests:** handlers with substituted interfaces, focused on the guarantees above.
- **Infrastructure tests:** mapping to and from vendor formats, the slide template, and that every database query can be turned into SQL. They make no network calls.
- **Api tests:** the endpoints and the sign-in over local HTTP, with the database, storage, job queue and Auth0 substituted.
- **Not automated:** database behaviour, real rendering and real vendor calls. The first full run covers these by hand.

## Success criteria for V1

- [ ] The solution builds without warnings and all tests pass.
- [ ] A triggered run delivers a readable preview to Telegram.
- [ ] Tapping Approve twice creates one Buffer post.
- [ ] Stopping the app straight after a tap, then restarting it, neither loses nor repeats the decision.
- [ ] A text reply regenerates only the slides it affects.
- [ ] The system posts for seven days in a row without help beyond approving.

## Out of scope for now

- Arabic text. The slide template already supports right-to-left layout.
- Approval by WhatsApp or email.
- More than one approver, account or social network.
- Running more than one instance. This would need Telegram webhooks instead of polling.
- A web interface beyond the Hangfire dashboard and the API docs.

## Open questions

- **Ungraded hadith.** Some of the 18 collections include weak hadith, and a hadith without a grade is accepted. Should ungraded ones only be accepted from collections that are sahih throughout?
- **The same hadith in two collections.** Repeats are recognised by collection and number, so one that appears in both Bukhari and Nawawi can be posted twice. Is that acceptable?
- **Hadith numbers.** The source slide links to sunnah.com using the number from sunnahsource.org, which has no public pages. The two should match, but this has not been checked on real data.
- **Hosting.** Where will it run? It needs to be a single instance that is up for the daily run and while you reply.
- **Backups.** The database is the only record of which hadith were used. How will it be backed up?
- **Image model.** `gemini-3.1-flash-lite-image` replaced Imagen, which Google shut down in August 2026. Is its quality good enough? It has no setting that forbids people, so that rests on the prompt and the approver.
- **Buffer uploads.** The upload response format is taken from the docs and has not been seen for real.
