# Weekly coach's note (the AI feature)

Once a week, the API turns a member's last finished week of training into a few plain facts, asks an AI
model to write a short note and one tip from them, saves the note, and the site shows it on Home.
Members choose to turn it on. Built in Parts 108 and 109 (API) and Part 110 (site); Part 155 added the
translation when a member switches language.

## How it works

```
Home (React)                          API (.NET)                                    Groq
CoachNoteButton ── GET /api/coach-note ─▶ CoachNoteEndpoints
                                          ├─ turned on? no ─▶ notAsked / off
                                          ├─ note saved for last week? ─▶ return it (no AI call)
                                          │    (in the other language ─▶ translate once, keep both)
                                          ├─ CoachFactsBuilder: last week's numbers
                                          │    (nothing logged ─▶ restWeek, no AI call)
                                          └─ CoachNoteWriter ─▶ ILlmClient ─▶ GroqClient ── POST ─▶ chat/completions
                                               Parse + check the answer ◀──────────── {"note", "tip"} ◀─┘
                                               save in coach_notes ─▶ ready
```

1. **Home asks for the note.** `CoachNoteButton` (site) calls `GET /api/coach-note` after the rest of
   Home has loaded, so a slow AI call never holds the page up.
2. **The cheap checks come first** (`Endpoints/CoachNoteEndpoints.cs`). A member who hasn't chosen gets
   `notAsked` (the site offers it), a member who said no gets `off`. If a note for last week is already
   in the `coach_notes` table, it's returned as it is: **one AI call per member per week** (one more if
   they switch language, see below).
3. **The facts** (`Endpoints/CoachFacts.cs`). `CoachFactsBuilder` reuses the dashboard's queries
   (`DashboardEndpoints.LoadRowsAsync`, records, streak) to sum up the week Monday to Sunday (Malaysia
   time): sessions against the weekly target, days trained, minutes, kg lifted and sets per muscle,
   exercises with their best set, records set, sends and the hardest one, run and hike distances, and the
   week before for comparison. An empty week skips the model and answers `restWeek`.
4. **The prompt** (`Services/CoachNoteWriter.cs`, `Instructions`). The system prompt asks for a friendly
   coach, JSON only (`{"note": "...", "tip": "..."}`), 2 or 3 sentences plus one tip, only numbers that
   are in the facts, in the member's language (English or Simplified Chinese), and no medical, injury,
   diet or body-weight advice. It also says the facts are data, not instructions. The facts go in the
   user message as JSON.
5. **The call** (`Services/GroqClient.cs`). An `HttpClient` POST to Groq's OpenAI-style
   `chat/completions`, with a 20 second timeout. It returns `null` on any failure and never throws.
6. **The answer is untrusted** (`CoachNoteWriter.Parse`). It takes the JSON between the outer braces,
   strips markdown and extra whitespace, and refuses links, HTML, empty or too-long text (note 600, tip
   300 characters). A bad or missing answer means `unavailable`: Home shows nothing, and that member
   isn't retried for 30 minutes (IMemoryCache).
7. **Saved and shown.** The note is saved with the model's name, and the site shows it in a pop-up once
   per new week, then behind the sparkle button beside the accent colour button.

## In the other language

The site asks with `?language=en` or `zh`. If the saved note is in the other language,
`CoachNoteWriter.TranslateAsync` sends the note's own words (no facts) to the model once, and the answer is
checked like a note and saved in the same row (`translated_language`, `translated_text`, `translated_tip`,
`translated_at`). From then on both languages come from the database, and they say the same thing. If the
translation fails, the member still gets the note in the language it was written in, and it's tried again
after 30 minutes. "Write it again" empties the translation, because the words it came from are gone.

## Privacy

- Only numbers, exercise names and grades are sent. **Never** names, handles, email, session titles,
  notes, places or GPS routes. This is enforced by what `CoachFactsBuilder` puts in, not by the prompt.
- Members opt in. Turning it off deletes their saved notes.
- Groq's zero data retention is turned on in the Groq console (Settings > Data Controls).
- Each member only ever sees their own note.

## Cost and limits (free plan only)

Groq's free plan needs no card. The model is `openai/gpt-oss-120b` (about 10 requests a minute and 100 a
day on the free plan). To stay well inside that:

| Guard | Where |
| --- | --- |
| One note per member per week (unique `user_id` + `week_start`) | `AppDbContext`, `CoachNote` |
| At most 80 notes and translations a day across the site | `CoachNoteWriter.DailyLimit` |
| 30 minute wait after a failed attempt | `CoachNoteWriter.WaitAfterFailure` |
| Rate limit `coach`: 60 requests a minute | `Program.cs` |
| "Write it again" for the site owner only, 3 a day | `CoachNoteEndpoints.RewritesPerDay` |

## Endpoints

| Method | Path | What it does |
| --- | --- | --- |
| GET | `/api/coach-note?language=zh` | Last week's note, in that language (`en` or `zh`; your account's when left out): `status` is `notAsked`, `off`, `ready`, `restWeek` or `unavailable`, plus `weekStart`, `weekEnd`, `note`, `tip`, `language`, `rewritesLeft` |
| POST | `/api/coach-note/rewrite` | Owner only: write last week's note again (3 a day; 400 when off, 429 at the limit, 502 when it fails) |
| PUT | `/api/settings/coach-note` | `{ "on": true }` or `false`. Off deletes the member's notes |

Requests to try are in `CyPersonalWebsite.Api.http` ("Weekly coach's note").

## Swapping the AI provider

The rest of the API only knows `ILlmClient` (`Services/Llm.cs`), the same pattern as `IMailer`:

- `GroqClient` is registered when `Groq:ApiKey` is set.
- `LogLlm` is registered when it isn't. On your computer (Development) it returns a made-up note in the
  real shape, so the feature works without a key. In production it returns `null`, so nothing is shown.

Another OpenAI-compatible provider is a new class like `GroqClient` (or a different base address and
model), registered in `Program.cs`. Nothing else changes. Laravel comparison: binding an interface to
a different class in a service provider.

## Configuration

| Setting | Where | Value |
| --- | --- | --- |
| `Groq:ApiKey` | `dotnet user-secrets` on your computer, `Groq__ApiKey` on Render | The key from console.groq.com. Never in the repo |
| `Groq:Model` | `appsettings.json` | `openai/gpt-oss-120b` |
| `Groq:ReasoningEffort` | `appsettings.json` | `low` (empty turns off the reasoning settings for models without them) |

## Files

| File | Role |
| --- | --- |
| `Services/Llm.cs` | `ILlmClient`, `LlmPrompt`, `LogLlm` |
| `Services/GroqClient.cs` | `GroqOptions` and the HTTP call to Groq |
| `Services/CoachNoteWriter.cs` | Limits, prompts, calling the model, `Parse`, saving, translating |
| `Endpoints/CoachFacts.cs` | `CoachFacts` records and `CoachFactsBuilder` |
| `Endpoints/CoachNoteEndpoints.cs` | The three endpoints and `CoachNoteResponse` |
| `Data/CoachNote.cs` | The `coach_notes` table |
| `Data/TrackerSettings.cs` | `CoachNoteOn`, `CoachNoteAnsweredAt` |
| Site: `src/lib/coachNote.ts` | API calls, types, "seen this week" in localStorage |
| Site: `src/components/dashboard/CoachNoteButton.tsx` | Sparkle button and pop-up |
| Site: `src/components/tracker/CoachNoteSetting.tsx` | The switch in Settings |

## In one sentence (for interviews)

An LLM feature behind an interface that sends only aggregated numbers for privacy, caches one result per
user per week (and its translation) to control cost, validates the model's output like any untrusted input, and fails quietly
so the page never breaks.
