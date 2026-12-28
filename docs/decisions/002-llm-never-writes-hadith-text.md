# ADR-002: The LLM never writes hadith text

## Status
Accepted

## Date
2026-12-25

## Context
Misquoting a hadith is the worst thing this system could do. LLMs paraphrase, even when told to quote exactly. The slides still need LLM-written text around the hadith, and long hadith need splitting across two slides.

## Decision
The LLM gets the hadith as background only. Its output format has no field for hadith text, and the prompt forbids quoting or paraphrasing it.

The domain does the rest:
- `Hadith.SplitIntoParts()` cuts the text at a sentence end.
- `CarouselDraft` places the parts on the slides, then checks that joining them gives back the source text. If not, it throws.
- Change requests from the approver can't alter the hadith either.

Images are generated without any text. The words are laid over them as HTML, so an image model can't garble them.

## Alternatives considered

### Let the LLM return the hadith split across slides, then compare it with the source
- Pros: the LLM may find a more natural break.
- Cons: every mismatch needs a retry, and the guarantee rests on the comparison alone.
- Rejected: more ways to fail, for little gain.

### Let the LLM choose only the sentence to split at
- Pros: the text stays safe.
- Cons: the model can still choose a split that doesn't fit the slides.
- Rejected: this was the first design. Picking the most balanced sentence break in code is simpler and always gives the same result.

## Consequences
- Hadith that don't split into two parts of at most 550 characters are skipped, so some are never posted.
- The hook, reflection and caption can still misrepresent the hadith. Only the approver catches that.
- `Hadith.Normalize` collapses whitespace. That is the only change ever made to the wording; the narrator line is moved to its own line, not rewritten.
