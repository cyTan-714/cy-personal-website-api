# cy-personal-website-api

The backend for my personal website, [tancheeyang.com](https://tancheeyang.com). The frontend lives in [cy-personal-website](https://github.com/cyTan-714/cy-personal-website).

It runs at **https://api.tancheeyang.com**. It handles the site's Ping button, user accounts, visitor stats and my exercise tracker: the gym, bouldering, runs and hikes, and body weight, with a dashboard and a public page.

## Tech stack

- ASP.NET Core (.NET 10) with minimal APIs
- PostgreSQL on Neon's free plan, with Entity Framework Core and migrations
- Accounts with ASP.NET Core Identity, signed in with a secure cookie
- Docker, using a multi-stage build
- A weekly coach's note written by an AI model (Groq's free plan), asked from C# with HttpClient
- Hosted on Render's free plan, deployed automatically on every push to `main`

## Endpoints

| Method | Path | Returns |
|---|---|---|
| GET | `/` | Plain text: "My API is running" |
| GET | `/api/hello` | JSON with a `message` and the server's current UTC time (`serverTime`) |
| POST | `/api/pings` | Saves a ping and returns the same JSON plus `pingCount`, the total so far. Limited to 30 requests a minute |
| GET | `/api/auth/registration` | `{ "open": true }` or `{ "open": false }`: whether sign-up is open |
| POST | `/api/auth/register` | Creates an account, only while sign-up is open (`Auth:AllowRegistration`). Needs `howYouKnowMe` (up to 500 characters); `displayName` is optional, up to 40 characters, without @. Emails a link to confirm the address; the account then waits for the owner's approval (see Accounts below). An email that already has an account gets the same 200 answer, and the address's owner gets an email instead, so sign-up never tells who has an account. An optional `language` (`en` or `zh`, the site's language at the time) decides which language the emails come in |
| POST | `/api/auth/confirm-email` | Confirms an email address from the link's `userId` and `token` (204), and tells the owner about the new sign-up. 400 if the link has expired (after a day) or isn't valid |
| POST | `/api/auth/confirm-email/resend` | Emails a new confirmation link to `email` if it has an unconfirmed account, at most once every 2 minutes. Always 204, so it never tells who has an account |
| POST | `/api/auth/login` | Signs in and sets the login cookie. Limited to 10 attempts a minute; 5 wrong passwords lock the account for 5 minutes. The right password with an unconfirmed email gives 403 with `"code": "emailNotConfirmed"` |
| POST | `/api/auth/forgot-password` | Emails a link to reset the password of `email`, if it has a confirmed account; at most once every 2 minutes. Always 204, so it never tells who has an account |
| POST | `/api/auth/reset-password` | Sets a new `password` from the link's `userId` and `token` (204), lifts a lockout, signs the account out elsewhere and emails them that it changed. 400 with `detail` if the link has expired (after an hour) or was used; 400 with `errors` if the password breaks a rule |
| POST | `/api/auth/logout` | Signs out |
| PUT | `/api/auth/avatar` | Approved members. Chooses your picture: one of the site's icons on a colour, such as `kettlebell-sky`, or `initials-sky` for your initials on a colour (the keys are in `Data/Avatars.cs`), or `photo` to go back to the photo you uploaded; `null` or blank goes back to your initials on green. Choosing an icon keeps your photo. 400 for a key that isn't on the list. Answers like `/api/auth/me` |
| PUT | `/api/auth/avatar/photo` | Approved members. The body is a picture (`image/webp`, `image/jpeg` or `image/png`, up to 150 KB; the type is read from the file, not the header), which becomes your picture. Replaces any photo you had, with a new address. 413 when it's too big, 400 for anything else. At most 20 uploads a minute in all. Answers like `/api/auth/me` |
| DELETE | `/api/auth/avatar/photo` | Approved members. Removes your photo; if it was your picture you're back to initials on green. Answers like `/api/auth/me` |
| GET | `/api/avatars/{code}` | Anyone. An uploaded photo, by the code in a picture's key (`photo-<code>`). Cached for a year (a new upload gets a new code), `nosniff`, 404 for an unknown code |
| PUT | `/api/auth/display-name` | Changes or clears (`null` or blank) your display name, the name other people see on your public sessions and reviews. Up to 40 characters, without @. Answers like `/api/auth/me`. Works for accounts still waiting, too |
| PUT | `/api/auth/language` | Chooses the site's language for you, `{ "language": "en" }` or `"zh"` (Simplified Chinese): your emails come in it, and the site switches to it when you sign in. 400 with a code for anything else. Answers like `/api/auth/me`. Works for accounts still waiting, too |
| GET | `/api/auth/handle/check?handle=aina` | Approved members. Whether a handle could be yours, for the site to say as you type: `handle` as it would be saved (lower case), `available`, and `error` when it breaks a rule. Your own handle counts as available. Never says who has a handle, plus `code` and `args` for that error (see Error codes below) |
| PUT | `/api/auth/handle` | Approved members. Chooses, changes or clears (`null` or blank) your handle, your page's address (`/u/aina`). 3 to 20 letters, numbers and `_`, saved in lower case; not the start of your email. 409 when it's taken or one of the site's own words. Answers like `/api/auth/me` |
| GET | `/api/auth/me` | The signed-in user's email, display name, `isOwner` (whether they're the site's owner) and `approved` (false while waiting for the owner) and `handle` (your page's address, or null) and `avatar` (your picture's key, or null for initials; `photo-<code>` for an uploaded photo) and `photo` (the key of the photo you uploaded, even while you use an icon, or null) and `language` (`en` or `zh`), or 401. Works for accounts still waiting, too |
| GET | `/api/members` | Owner only. Accounts that confirmed their email: `waiting` (oldest first) and `approved` (most recently approved first), each with its email, display name, `howYouKnowMe`, `createdAt`, `approvedAt` and `avatar` |
| GET | `/api/members/waiting-count` | Owner only. `{ "count": 2 }`: how many accounts are waiting, for the badge on the Members link |
| POST | `/api/members/{id}/approve` | Owner only. Lets the account in and emails them (204). Approving twice changes nothing |
| DELETE | `/api/members/{id}/photo` | Owner only. Removes a member's uploaded photo (they go back to initials), 204, or 404 when they have none |
| POST | `/api/members/{id}/reject` | Owner only. Deletes a waiting account, without an email (204). 409 for an approved account |
| POST | `/api/events` | Records a page view or a click, e.g. `{ "name": "page_view", "path": "/projects" }`. Only known event names; limited to 120 a minute. Bots and the owner's own visits aren't counted |
| GET | `/api/stats?days=30` | Visits and page views per day, top pages, referrers, clicks and the latest visits with their shortened IP addresses. Owner only: 401 signed out, 403 for any other account |
| GET | `/api/grading` | The grade systems (BUMP dots, V-scale, Font) with their grades, easiest first. BUMP's dots come with Gear Loop's rough V and Font estimates |
| GET | `/api/places` | Every bouldering place with its rating. Signed in, the ones you've climbed at come first, with your last visit and your own rating |
| GET | `/api/places/{slug}` | One place, e.g. `/api/places/bump-jaya-one`, with its reviews (each with the writer's display name and `authorAvatar`) and its other branches |
| GET | `/api/places/{slug}/sessions?before=&beforeId=&limit=10` | The sessions at a place that the caller may see, from everyone, newest first, each with who it's by (a display name, never an email, their handle for a link, or null, and their `avatar`) and `isYours` (true only on the caller's own, never for visitors); `count` is how many in all, with `hasMore`. The same visibility rule as the tracker page, and `?asVisitor=true` |
| GET | `/api/public/tracker` | My tracker page as the caller may see it: the streak, a year of activity, personal records, the grade pyramid and the latest sessions. Visitors get the summary and public sessions; members (signed in) the community ones too, all in full. A run or hike shown in full has its `onFootRecords` and `routeOutline` (cut by privacy zones, about 120 points). `?asVisitor=true` shows a member the visitors' view. 404 until `Site:OwnerEmail` is set |
| GET | `/api/public/tracker/sessions?before=&beforeId=&limit=10` | Older sessions for that page, newest first, with `hasMore`. The same viewer rule and `asVisitor` |
| GET | `/api/u/{handle}` | A member's page, such as `/api/u/aina`: `member` (display name, handle, `isOwner`, `avatar`) and `page`, the same as `/api/public/tracker` for that member, as the caller may see it. Handles are matched in lower case. 404 for a handle nobody approved has. `?asVisitor=true` as on the tracker page |
| GET | `/api/u/{handle}/sessions?before=&beforeId=&limit=10&type=&sport=` | Older sessions for that page, newest first, with `hasMore`. The same viewer rule and `asVisitor`. `?type=gym` or `?sport=yoga` only gives that kind, with the same words as `/api/sessions` |

### Exercise tracker (signed-in only)

| Method | Path | Returns |
|---|---|---|
| GET | `/api/feed?before=&beforeId=&limit=10` | The Community feed: everyone's Community, Public summary and Public sessions (yours too), newest first, all in full, each with who it's by (`author`: display name, `isOwner`, handle, `avatar`), `isYours` and, on your own, `kudosFrom` (who gave kudos); with `hasMore`. Each session has `notesCount`, how many notes it has, or null when its author switched notes off (and always null on the pages visitors see). Pages like the tracker page; Home asks for `?limit=3`. Never a note, comment or email |
| GET | `/api/community/islands?search=&page=1&size=10` | The Community neighbourhood: `you` and your `neighbours`, a page at a time (20 at most), with `count` for how many there are in all. A neighbour is an approved member with a handle who shares at least one session, whoever trained most recently first. Each has `member` (display name, handle, `isOwner`, `avatar`), `island` (what stands on it), `sharedSessions` and `newest` (kind and start). `?search=` looks in names and handles, never emails. Everything counts only the sessions members may see, your own island too |
| GET | `/api/community/islands/{handle}` | Visiting one island, yours included: `member`, `isYours`, `island`, `sharedSessions` and `places`, one for each kind of training they share, with its `piece` on the island (or null), how many `sessions` and the `newest` one in full, and `rooms`, the places on the island you can go into, each with its `place` and `room`. 404 for a handle nobody approved has. Older sessions come from `/api/u/{handle}/sessions` |
| GET | `/api/community/island` | Your own island, for building it: `island`, `built` (whether you ever saved one) and `suggested`, the one filled from what you share, which others see until you build |
| PUT | `/api/community/island` | Saves your whole island: `house` (`orangeRoof`, `blueRoof`, `leafRoof`, `logCabin`), the plots `backLeft`, `backRight`, `frontLeft`, `frontRight` (`gym`, `climbingWall`, `pool`, `track`, `court`, `camp`, `yogaGarden`, `punchBag`) and the spots `spotLeft`, `spotRight`, `spotFront` (`flowers`, `waterfall`, `lamp`, `bicycle`). Anything left out is empty |
| DELETE | `/api/community/island` | Goes back to the island that fills itself from what you share |
| GET | `/api/community/rooms/{place}` | The inside of a place on your island, for changing it: `place`, `room`, `changed` (whether you ever saved one) and `standard`, how it looks until you do. Every place has one (`gym`, `climbingWall`, `pool`, `track`, `court`, `camp`, `yogaGarden`, `punchBag`); 404 for anything else |
| PUT | `/api/community/rooms/{place}` | Saves the whole room: `wall` (`cocoa`, `peach`, `butter`, `sage`, `sky`, `lilac`) and the spots `left`, `front`, `right` (`plant`, `punchBag`, `radio`, `dumbbells`, `kettlebells`, `lamp`, `trophy`, `bench`, `bell`; the punch bag doesn't fit in front). Anything left out is empty |
| DELETE | `/api/community/rooms/{place}` | Goes back to the standard room |
| GET | `/api/dashboard` | The dashboard's numbers: this week against your weekly target (with `runM`, `hikeM` and `climbM`, this week's runs and hikes in metres), your streak, body weight, a year of activity, the grade pyramid, personal records and recent sessions (each with its `recordCount`, as in `/api/sessions`), `onFootRecords`, your latest ten run and hike records, newest first, and `activityRecords`, the same for swims and rides. `whatsNewSeenOn`: the date of the newest "What's new" you've seen, or null. `showWelcome`: whether Home shows the welcome card (no sessions yet, and not closed); `setUp`: whether the first-time setup was saved. `island`: your island on Home, with the weeks you've trained, each place's sessions, `size` (`starter`, `medium`, `full`) and `nextAt`, the hidden places you've `found`, how many are left (`toFind`), and what Pip still has to show you (`unseen`) |
| POST | `/api/dashboard/welcome/dismiss` | Closes the welcome card for good (204). Sending it again keeps the first time |
| POST | `/api/dashboard/whats-new/seen` | `{ "date": "2026-12-28" }` remembers the newest "What's new" you've seen, on every device (204). It only moves forward |
| POST | `/api/dashboard/island/seen` | `{ "unlocks": ["gymMedium", "waterfall"] }` remembers what Pip has shown you on your island, on every device (204). Sending it again keeps the first time |
| GET | `/api/settings` | Your tracker settings: rest timer, default visibility, weight steps, weekly target, `setUp` (whether the first-time setup was saved), `coachNoteOn`, and `notesOn` (whether others can leave notes on your sessions). The first visit to the tracker sets the account up |
| PUT | `/api/settings` | Saves the settings. `weeklyTarget` and `notesOn` can be left out, and then they stay as they are. `setUp: true` marks the first-time setup saved; left out or false changes nothing |
| GET | `/api/coach-note` | Your coach's note for last week (`weekStart` Monday to `weekEnd` Sunday). `status` says what Home shows: `notAsked` (offer it), `off`, `ready` (with `note`, `tip` and `language`), `restWeek` (nothing logged; the model isn't asked) or `unavailable` (no note this time). Written the first time you ask in a week, then read from the database. `?language=en` or `zh` asks for it in the site's language (your account's without it): a note saved in the other one is translated once and kept beside it. Only numbers and exercise names are sent to the model. `rewritesLeft` is for the owner. Rate limit `coach` |
| POST | `/api/coach-note/rewrite` | Owner only: writes last week's note again, 3 times a day, in `?language=` like the GET (429 after that, 502 if the model doesn't answer) |
| PUT | `/api/settings/coach-note` | `{ "on": true }` turns the weekly note on, `false` off (and deletes your saved notes). Either one stops Home offering it |
| GET | `/api/exercises` | The 80 built-in exercises plus your own, each with its weight step |
| POST | `/api/exercises` | Adds an exercise of your own. 409, with the existing id, if the name is taken |
| PUT | `/api/exercises/{id}` | Renames one of your own exercises, or changes its group or equipment |
| PUT | `/api/exercises/{id}/step` | Gives an exercise its own weight step, or `null` for the default |
| GET | `/api/workouts` | Your workouts in order, with their exercise names, when you last did each, and each one's `cover` |
| GET | `/api/workouts/starters` | Push, Pull and Leg day as templates, with their exercises and `cover`, to start a new workout from. Nothing is saved |
| GET | `/api/workouts/{id}` | One workout with its exercises |
| POST | `/api/workouts` | Creates a workout from a name, a list of exercise ids and, optionally, a `cover` |
| PUT | `/api/workouts/{id}` | Saves a workout's new name and exercises, and its `cover` when sent (left out keeps it, `""` takes it away) |
| PUT | `/api/workouts/order` | Puts your workouts in a new order |
| DELETE | `/api/workouts/{id}` | Deletes a workout. Its sessions stay |
| GET | `/api/workouts/{id}/draft?before=` | A new session filled in from last time, with best sets and weight steps. `before` (optional) fills it from the sessions before that time, for a session added afterwards |
| GET | `/api/activities` | The activities you added yourself (`id`, `name`, `icon`), A to Z |
| POST | `/api/activities` | Adds one: a `name` of up to 40 characters and an `icon` (`ball`, `racket`, `person`, `water`, `timer` or `star`). 409, with the existing id, if you have one with that name. One you took off the list comes back. Up to 50 |
| PUT | `/api/activities/{id}` | Renames one of yours or changes its icon, on its old sessions too |
| DELETE | `/api/activities/{id}` | Takes one off your list. Its sessions stay and keep its name |
| GET | `/api/sessions?type=&sport=&q=&name=&before=&beforeId=&limit=20` | Your sessions, newest first, with their totals and `recordCount`, how many personal records each one set (for History's PR badge). `type` is `gym`, `bouldering`, `run`, `hike`, `activity` or `trained` for one kind only, and `sport` is `badminton`, `swimming`, `muayThai`, `cycling`, `yoga` or `other` for one sport (left out: every kind). Activities have `sport`, `ownActivity`, `effort` and `details`. Runs and hikes have `distanceM` and `elevationGainM`. Pages by start time and id, like the public pages. `q` searches them (see Searching below), and then each has `match`: why it was found (`kind`, `text`, `weightKg`, `reps`), or null when its title says so |
| GET | `/api/sessions/months?type=&sport=&q=&name=&zone=` | How many sessions each month has (`month` such as `2026-12`, `count`), newest first, with the same filters and search. Months are Malaysian ones unless `zone` names another time zone |
| GET | `/api/sessions/kinds` | The kinds of session you've logged (`type`, `sport`, `count`), the most logged first, for History's filter |
| GET | `/api/sessions/{id}` | One session with its sets, volume and records, and `kudos`: who gave it kudos (display name, handle and `avatar`), oldest first. A run or hike has `onFootRecords`: the run and hike records it set (`kind`, `value`, `previous`). A swim or ride has `activityRecords` the same way |
| POST | `/api/sessions` | Saves a gym, bouldering, run or hike session, or another sport (`"type": "activity"`), logged live or added afterwards with a past date. A run or hike has `distanceM`, an `endedAt` and, if known, `elevationGainM`; one from a GPX file also has its `route` (every point as `[latitude, longitude, height, seconds]`), and then the distance and climb are worked out from the route. An activity has a `sport`, an `endedAt`, that sport's `details` and, if you like, an `effort` (`easy`, `moderate` or `hard`). Sending the same `clientId` again returns the saved one |
| POST | `/api/sessions/trained` | "I trained today": `{ "clientId", "date" }` (`date` left out: today) logs that you exercised that day, nothing else. 409, with the `sessionId`, if the day already has a session. Undo it with DELETE `/api/sessions/{id}` |
| PUT | `/api/sessions/{id}` | Changes a saved session: title, times, note, visibility, and its exercises and sets, its place and climbs, its distance and climb, or its effort and details. 400 for an "I trained today" |
| GET | `/api/sessions/{id}/route` | One of your runs or hikes' route, for its map: the thinned points as `[latitude, longitude, height, seconds]` and the km splits (`distanceM`, `seconds`, `climbM`). 404 when it has none. `/api/sessions/{id}` says `hasRoute` |
| GET | `/api/sessions/{id}/route/others` | The same route as everyone else sees it, with your privacy zones and hidden ends cut out: `pieces`, each a list of `[latitude, longitude]`. For checking before you share |
| GET | `/api/privacy-zones` | Your privacy zones (`id`, `name`, `lat`, `lon`, `radiusM`, as you placed them) and `hideRouteEnds` |
| POST | `/api/privacy-zones` | Adds a zone: `name` (up to 40 characters), `lat`, `lon` and `radiusM` (200, 500 or 1000). Up to 10 |
| DELETE | `/api/privacy-zones/{id}` | Deletes one of your zones |
| PUT | `/api/privacy-zones/settings` | `{ "hideRouteEnds": true }` hides the first and last 200 m of your routes from others (the default); false shows them |
| PUT | `/api/sessions/{id}/visibility` | Changes who can see a session: `private`, `community`, `summary` (public summary) or `public` |
| DELETE | `/api/sessions/{id}` | Deletes a session |
| PUT | `/api/sessions/{id}/kudos` | Gives kudos to someone else's session that members may see (Community, Public summary or Public), once: sending it again changes nothing. Answers `{ "count", "gave" }`. 404 for a session members can't see, 400 for your own |
| DELETE | `/api/sessions/{id}/kudos` | Takes your kudos back. Answers `{ "count", "gave" }` |
| POST | `/api/sessions/{id}/comments` | Adds a comment to one of your sessions |
| DELETE | `/api/sessions/{id}/comments/{commentId}` | Deletes one of your comments |
| GET | `/api/sessions/{id}/notes` | The notes members left on a session, oldest first: `notesOn` (false when its owner switched them off), `canWrite`, and `notes`, each with `author` (display name, handle, `isOwner`, `avatar`), `text`, `isYours` and `canDelete`. 404 for a session members can't see. Visitors never get notes |
| POST | `/api/sessions/{id}/notes` | Leaves a note: `{ "text": "Nice pace!" }`, up to 300 characters, 100 a session, and 20 in 10 minutes for each member. 400 when notes are off, or on your own "Only me" session |
| DELETE | `/api/sessions/{id}/notes/{noteId}` | Deletes a note: your own, any on your session, or, for the site's owner, any on a session members can see. 204 either way |
| GET | `/api/notes` | Your mailbox: the newest 20 notes from other members on your sessions, each with its `session` and `isNew`, and `newCount`, how many came since you last looked |
| POST | `/api/notes/seen` | `{ "noteId": 12 }` remembers the newest note you've seen, on every device (204). It only moves forward |
| POST | `/api/places` | Adds a bouldering place. Places are public. 409, with the existing id, if the name and branch are taken |
| PUT | `/api/places/{id}` | Changes a place you added. The built-in places can't be changed |
| PUT | `/api/places/{id}/review` | Rates a place: 1 to 5 stars and an optional text. One review per person and place, so this also edits it |
| DELETE | `/api/places/{id}/review` | Deletes your review of a place |
| GET | `/api/weight?days=84` | Your latest weigh-in and the one before it, your goal, and your weigh-ins for the chart, each with its 7-day average |
| PUT | `/api/weight/{date}` | Logs your weight for a day, e.g. `/api/weight/2026-12-03`. One weigh-in a day, so sending another replaces it |
| DELETE | `/api/weight/{date}` | Deletes a day's weigh-in |
| PUT | `/api/weight/goal` | Sets or changes your goal: gain, lose or keep, a target weight and an optional date |
| DELETE | `/api/weight/goal` | Removes your goal |
| GET | `/api/push/public-key` | The public half of the notification key pair, `{ "publicKey" }`, which a phone needs to turn notifications on. `null` while the `Push` keys aren't set |
| PUT | `/api/push/subscription` | This phone gets your notifications: the browser's subscription, `{ "endpoint", "keys": { "p256dh", "auth" } }`. Only https addresses at Apple's, Google's, Mozilla's or Microsoft's push services. Sending it again updates the keys; an address another account had moves to you. At most 10 phones an account (the oldest go) |
| POST | `/api/push/subscription/remove` | This phone stops getting your notifications: `{ "endpoint" }`. 204 either way |
| POST | `/api/push/test` | Sends a test notification to one of your phones in a moment: `{ "endpoint" }`. 202, or 404 when it isn't yours. 20 a minute in total |
| GET | `/api/push/settings` | Which notifications you get, on every phone: `{ "kudos", "newSignUps", "notes" }`. `newSignUps` is only the owner's: `null` for everyone else |
| PUT | `/api/push/settings` | Changes them; any can be left out |

### Error codes

Every error the site shows comes with a code next to its English text, so the site can show it in the member's language. A problem reply gets `code` (and `args` when the message has values in it, such as an exercise's name): `{ "detail": "Wrong email or password.", "code": "wrongEmailOrPassword" }`. A validation reply gets `codes`, shaped like `errors`: `{ "errors": { "Name": ["Give the workout a name of up to 60 characters."] }, "codes": { "Name": [{ "code": "workoutName", "args": null }] } }`. The English text is unchanged, and a message without a code gets `null`. The list is in `Endpoints/ErrorCodes.cs`, matched by the English text, so changing a message means changing its line there too.

## Visitor stats

The site sends an event for each page view and for a few clicks (resume download, email, GitHub and LinkedIn links, the Ping button). Each event keeps its name, the page, the website the visit came from (on its first page), the time and a shortened IP address. The last part of an IPv4 address is set to 0, so 203.0.113.57 is kept as 203.0.113.0, and an IPv6 address keeps only its first three groups. That shows roughly where visits come from, without pointing at one person. The full address is never stored, and the shortened one is cleared after 60 days (`Services/VisitorIpCleanup.cs`), while the visit itself stays for the counts. No cookies and no browser details are stored. Bots and the owner's own visits aren't counted; everyone else's are, signed in or not. Only the owner can read the stats. Days are counted in Malaysian time.

On Render, every request comes through Cloudflare, so the visitor's address is read from the `True-Client-IP` header that Cloudflare adds, or else `CF-Connecting-IP` (`Endpoints/VisitorIp.cs`). `X-Forwarded-For` isn't used: Render's proxy only adds to it, so a visitor could fake it.

## Exercise tracker

The gym, bouldering, body weight, the dashboard and the public tracker page are in place. The public place page comes next.

- **Exercises:** 80 built-in ones in `Data/StarterExercises.cs`, added by a migration. Their ids (1 to 999) never change, because sessions point at them. Exercises people add themselves are numbered from 1000.
- **Workouts:** a new account starts with none. Push, Pull and Leg day are templates to start one from (`Data/StarterWorkouts.cs`, `GET /api/workouts/starters`). Accounts set up before that were given a copy of each on their first visit, and keep them.
- **Workout covers:** each workout can have a cover, the picture on its card on the site's Workouts page. It's a key from `Data/WorkoutCovers.cs` (`chest`, `back`, `legs`, `glutes`, `arms`, `core`, `shoulders`, `fullbody`), and the site has the pictures, so only the key is stored; `null` is a plain card. The templates come with theirs (Push day `chest`, Pull day `back`, Leg day `legs`), and the AddWorkoutCovers migration gave the same covers to existing workouts named exactly Push day, Pull day or Leg day. Members pick a cover for their own workouts. Leaving `cover` out of a save keeps the cover, so the site from before covers can't wipe one.
- **Two ways to log:** live, while you train (a timer runs and you tick sets off), or afterwards, by entering a past date and start time (and how long it took, if you remember), then the sets. The API saves both the same way; a session without an end time is shown without a length.
- **Sessions:** the phone keeps a session until the server has saved it, and gives it a `clientId`, so a session sent twice is saved once.
- **Weights:** a dumbbell weight is for one dumbbell, so it counts twice in the volume. Only ticked-off sets count towards volume and records.
- **Records:** a set is a record when it beats your best from earlier sessions: heavier, or as heavy for more reps. The first time you do an exercise isn't a record.
- **Weight steps:** what the + kg button adds. Set by equipment in the settings, or for one exercise.
- **Places:** BUMP Bouldering's three branches (Jaya One, Pavilion Bukit Jalil and Sunway Square) are built in, in `Data/BuiltInPlaces.cs`, with ids 1 to 3. Places people add are numbered from 1000 and can be changed by whoever added them. Places are public: anyone can see their name, area, grading, links and reviews. Other gyms join the built-in list only once their details are confirmed.
- **Grading:** BUMP dots (1 to 12, then Alien), the V-scale (VB to V17) and Font (3 to 9A), listed easiest first in `Data/Grading.cs`. The V and Font estimates for BUMP's dots come from Gear Loop; BUMP publishes no official conversion, so they're always labelled as estimates.
- **Bouldering sessions:** saved through the same `POST /api/sessions` with `"type": "bouldering"`, a place and its problems: grade, attempts, sent or not yet, hold colour and a note. A send on the first go is a flash. The grades are in the place's own system unless the session picks another.
- **Runs and hikes:** saved through the same `POST /api/sessions` with `"type": "run"` or `"hike"`, a distance in whole metres (`distanceM`, 10 m to 200 km), an end time (a run or hike always has a length, up to 24 hours) and, if you know it, how far it went up (`elevationGainM`, up to 10,000 m; left out is null, not 0). No workout, exercises, place or climbs. Anything averaging over 30 km/h is turned away as a typo. They count as sessions toward the weekly target and streak, and the dashboard adds up this week's runs, hikes and climb. A run or hike from a GPX file has its route (`Data/SessionRoute.cs`): the site sends every point, and the API works out the distance (haversine), the climb (height changes of 2 m or more, which matched a Zepp hike to 2 m) and the km splits from all of them, then keeps only the points within 2 m of the line (Douglas-Peucker), a few hundred per route, as Postgres integer arrays. The route's totals replace the ones sent with it, and editing the session can't change them. The GPX file itself, and anything else in it such as heart rate, is never sent or stored. The fastest 1 km, 5 km and 10 km anywhere along a route with times are worked out from every point too, and saved with it, for the records.
- **Other sports:** badminton, swimming, Muay Thai, cycling and yoga, saved through the same `POST /api/sessions` with `"type": "activity"`, a `sport` and that sport's own details. Badminton: singles, doubles or mixed (needed) and each game's score. Swimming: a 25 m or 50 m pool or open water (needed), laps (one length each) and stroke; in a pool the distance is laps × length, in open water it's the one you give. Muay Thai: what you did (at least one), rounds and minutes per round. Cycling: outdoors or indoor (needed), distance, and the climb outdoors. Yoga: the style (needed) and what you focused on. All of them have an end time (up to 24 hours) and an optional effort. The details are one `jsonb` column, checked per sport (`Data/Activities.cs`, `Endpoints/ActivityRules.cs`), so another sport later needs no migration.
- **Your own activities:** anything else, with a name and an icon (`own_activities`). Only you have it in your list; a session you share shows its name. Taking one off your list keeps it on your old sessions.
- **Swim and ride records:** the longest swim and the longest ride, worked out like the others and in a list of their own (`activityRecords`).
- **I trained today:** a session of type `trained` with no details and no end time, for the weekly target, the streak and the activity grid. The target counts sessions, not days, so a day gets one only while it has no session, and a session logged on that day takes its place. It starts as Only me.
- **What's new:** the site shows its news once per member. The account keeps the date of the newest one seen; a new account starts at the day it was set up, so it doesn't get old news.
- **Pip's Training Island:** the island on Home grows with your training. All its numbers are in `Endpoints/IslandRules.cs`. Four places grow at 10 and 30 of their own sessions: the gym (with Muay Thai), the mountain (bouldering and hikes), the bay (swims) and the track (runs, rides and badminton). Pip's Home counts every session and grows at 25 and 100. Eight places are hidden: the first hike, Muay Thai, yoga, ride and badminton each open one, and 2, 6 and 20 weeks trained (any week with a session, in a row or not) open the other three. "I trained today" counts as what you said you did. `GET /api/dashboard` saves whatever is newly earned in `island_unlocks`, so nothing closes again when a session is deleted, and a member from before the island gets theirs from their whole history on their next visit. Only you see your island.
- **Community islands:** a second, smaller island for each member, which other members visit. It's separate from the one on Home: its member builds it (`Data/CommunityIsland.cs`), and until they do it's filled from the four kinds of training they share most (`Endpoints/CommunityIslandRules.cs`). Only shared sessions count, so an "Only me" session never shows on it, in its numbers or in who comes first. Visitors can go inside each of its places: its member picks that room's wall colour and three things in it (`Data/IslandRoom.cs`; what fits where is in `Endpoints/IslandRoomRules.cs`).
- **Privacy zones:** places a member hides from their routes, like home (`Data/PrivacyZone.cs`), up to 10, of 200, 500 or 1000 m. When a zone is added, the middle of the gap it cuts is moved a random distance (up to half the radius) in a random direction, and kept, so the edges of many cut routes point at that moved middle and not at the spot itself. The first and last 200 m of every route are hidden too, unless the member turns that off. Nothing is cut when a route is saved: the member always sees all of it, and everyone else gets it cut each time it's sent (`Data/RoutePrivacy.cs`), so a zone added later hides old routes as well. Only viewers who see a session in full get its route, as an outline of about 120 points (`Endpoints/RouteOutlines.cs`); a summary never shows one. A zone's spot is only ever sent back to its member, and its moved middle to nobody.
- **Run and hike records:** fastest 1K, 5K and 10K (runs), longest run, longest hike and biggest climb (hikes only, compared with your other hikes: a run sets no climb record), worked out like the gym's records: going through the sessions from the first, the first of each kind sets none. A run with a timed route uses its fastest stretch; a run added by hand counts for a distance when it's that far up to 5% over, timed by the whole run. They come in lists of their own (`onFootRecords`), so `records` keeps only gym and bouldering ones and older versions of the site never meet a kind they don't know.
- **Bouldering records:** a session sets one when its hardest send is harder than every problem you sent in earlier sessions in the same grade system ("First 7 dots"). Your first session in a grade system isn't a record.
- **Comments:** you can comment on your own sessions after saving them. They're your own diary: nobody else ever gets them.
- **Notes:** other members can leave a note on a session you share (`Data/SessionNote.cs`), in a table apart from your own comments. Every member who may see the session can read them, and visitors never can, or hear how many there are. Making a session "Only me" hides its notes from everyone else. Each member can switch notes off for their sessions, and turn the notification off on its own. The notification says who left a note, not what it says.
- **Reviews:** one per person and place, with 1 to 5 stars and an optional text. Reviews show the writer's display name, never their email.
- **Editing sessions:** a saved session can be changed afterwards, its sets or climbs included. Records aren't stored but worked out each time, so they follow the change.
- **Records in lists:** each session in `/api/sessions` and the dashboard's recent sessions has `recordCount`, worked out in one trip through your history up to the newest session on the page (`DashboardEndpoints.Records`, the same rules as a session's own page), so a list doesn't look records up one session at a time.
- **Searching:** `?q=` finds your own sessions by title, exercise, place, your own activity's name, and the notes and comments you wrote, in any letter case (`Endpoints/SessionSearch.cs`). With more than one word, each has to be somewhere in the session. The built-in exercises are stored in English, so the site sends the names whose translation fits as `name` (`?q=卧推&name=Bench press`), as often as needed. Up to 60 characters and 100 names.
- **Body weight:** one weigh-in a day, from 20 to 300 kg to one decimal place. A goal is gain, lose or keep, with a target weight and an optional date. The tracker never suggests an amount: it only checks that your target fits the direction. A goal starts from your latest weigh-in; changing only its target or date keeps that start, while switching between gain, lose and keep starts again.
- **Weekly target and streak:** how many sessions a week you're aiming for (3 to begin with), set in the settings. Your streak is the weeks in a row that reached it. This week joins the streak once it reaches the target, and doesn't break it before Sunday.
- **Dashboard:** this week's sessions, volume and sends; the streak; body weight; every day with a session in the last 52 weeks, with its minutes (sessions added without a length are counted separately); sends per grade over the last 90 days; your latest personal records; and your recent sessions.
- **Visibility:** four levels, from the most private. **Private** ("Only me"): nobody else. **Community**: members see it in full, visitors not at all. **Summary** ("Public summary"): visitors see the date, time and totals, members see it in full. **Public**: everyone sees everything. Members are people signed in to the site; visitors are everyone else. Every page that shows sessions to other people follows this one rule (`Endpoints/SessionAccess.cs`), and works out its numbers (streak, records, pyramid) only from the sessions that viewer can see, so they never hint at the others. New accounts start at Private.
- **Public tracker page:** shows the site owner's log (the account in `Site:OwnerEmail`) to each viewer by that rule, and the answer's `viewer` says which view it is: `visitor` or `member`. A signed-in member can add `?asVisitor=true` to see what visitors see. Its numbers are the sessions in the last 52 weeks, the streak, the activity grid, the personal records (the best bench press, squat and deadlift, and the hardest send) and the grade pyramid. In the feed, a session shown in full has its exercises and done sets, or its problems, with the records it set; a summary shown to a visitor has only its date, time and totals. Notes and comments never appear. The feed pages by start time and id (`?before=` and `&beforeId=`), so sessions that started at the same moment are never skipped. The code takes any account, not just the owner's, so profile pages for other members can use it later.
- **Place pages:** `/api/places/{slug}/sessions` lists the sessions at a place from everyone, by the same rule: a visitor gets the summary and public ones, a member the community ones too, all in full. Each comes with its author's display name (never their email) and whether it's the site's owner. A bouldering record ("First 7 dots") is worked out from that person's sessions the viewer can see, at every place, so it never hints at the others.
- **Days:** the tracker and the visitor stats count days in Malaysian time (`Endpoints/MalaysiaTime.cs`), and weeks run Monday to Sunday.

## Configuration

`AllowedOrigins` in `appsettings.json` lists the websites that may call the API from a browser (CORS).

`Auth:AllowRegistration` opens or closes sign-up. It's `false` in `appsettings.json`, so the live API never accepts sign-ups by accident, and `true` in `appsettings.Development.json` for testing on your computer. To open it on Render, add `Auth__AllowRegistration` = `true` under Environment.

`Site:OwnerEmail` is the email of the site's owner: you. Each time the API starts, that account gets the Owner role, and any other account that had it loses it (`Data/SiteOwner.cs`). Only the owner can read the visitor stats, and the public tracker page shows the owner's log. Until it's set, nobody is the owner and `/api/public/tracker` answers 404. It's empty in `appsettings.json`, and `test@example.com` in `appsettings.Development.json`: the test account in `CyPersonalWebsite.Api.http`. Set it to the email you sign in with:

- **Render:** add `Site__OwnerEmail` under Environment
- **Your computer:** `dotnet user-secrets set "Site:OwnerEmail" "<your email>"`. User secrets win over `appsettings.Development.json`.

The role travels in the login cookie, so after it's first given, sign out and back in once. An account created after the API started gets the role at the next start. An email isn't a password, but it is half of a sign-in, so yours stays out of the repo too.

`Site:Url` is the website's address, for the links in emails: `https://tancheeyang.com` in `appsettings.json`, and `http://localhost:5173` in `appsettings.Development.json`.

`Push:VapidPublicKey` and `Push:VapidPrivateKey` are the key pair that signs notifications to members' phones (Web Push), and `Push:Subject` tells Apple and Google whose they are: the site's address, never an email. Make the pair once with `dotnet run -- generate-vapid-keys`, then:

- **Render:** add `Push__VapidPublicKey` and `Push__VapidPrivateKey` under Environment
- **Your computer:** `dotnet user-secrets set "Push:VapidPublicKey" "<public key>"`, and the same for the private one

The private key is a secret: never in the repo. Changing the pair later means every phone has to turn notifications on again. Without the keys nothing is sent; the API writes what it would have sent to its log, and `/api/push/public-key` answers `null`, so the site keeps the switch hidden.

`Groq:ApiKey` is the key for the AI model that writes the weekly coach's note, on [Groq](https://console.groq.com)'s free plan (no card). `Groq:Model` (`openai/gpt-oss-120b`) and `Groq:ReasoningEffort` (`low`; empty for a model that doesn't reason) are in `appsettings.json`. The free plan allows 10 requests a minute and 100 a day for that model. Turn on zero data retention in Groq's Data Controls, so Groq keeps nothing it's sent. How the coach's note works, end to end: [docs/coach-note.md](docs/coach-note.md). The key is a secret:

- **Render:** add `Groq__ApiKey` under Environment
- **Your computer**, only to get real notes while testing: `dotnet user-secrets set "Groq:ApiKey" "<key>"`

The API asks for an `ILlmClient` (`Services/Llm.cs`): `GroqClient` (`Services/GroqClient.cs`) sends one HTTPS request to Groq's OpenAI-style chat API, with no package. Without a key, `LogLlm` stands in: on your computer it answers a sample, so the feature works without a key, and on Render it answers nothing, so nothing is sent and nothing can be charged. A failed or slow answer (20 s) is logged, never with what was sent, and never fails the request.

## Notifications

Members can get notifications on their phones, only in the installed app (the site turns them on there, from Settings > Notifications). It's free: Apple and Google deliver Web Push messages at no cost, signed with our own key pair.

- **Kudos on your session**, for everyone who leaves it on. More within six hours are counted in the newest one ("Mei and 2 others gave kudos"), which replaces the last one on the phone. The same person taking kudos back and giving it again doesn't send another within the hour.
- **New sign-up waiting**, for the owner only, when someone confirms their email. No name in it: the Members page has the details.
- Text in the member's language, with display names only, never an email.

Endpoints only drop a notification in a queue and answer straight away; a background worker sends it (`Services/PushQueue.cs`), like a queued notification in Laravel. A phone whose address the push service no longer knows (404 or 410) is forgotten. The queue lives in memory, so a notification can be lost if the free server restarts at that moment.

## Accounts

Signing up takes three steps before someone counts as a member:

1. **Sign up** with an email, a password, a display name and "How do you know me?".
2. **Confirm the email** from the link the API sends. Until then, signing in answers 403 with `emailNotConfirmed`, and the site can ask for a new link. Accounts that never confirm are deleted after 7 days (`Services/UnconfirmedAccountCleanup.cs`), so the email can sign up again.
3. **Wait for the owner.** Confirming emails the owner (`Site:OwnerEmail`). A waiting account can sign in, but every tracker endpoint answers 403 and pages that show other people's sessions treat it as a visitor (`Data/MemberApproval.cs`). The owner approves it, which emails the person, or rejects it, which deletes it without an email.

**Forgot password:** `/api/auth/forgot-password` emails a link that works for an hour and only once (`Data/PasswordResetTokens.cs`). Setting the new password changes the account's security stamp, so its other sign-ins stop working within 5 minutes: Identity checks each login cookie against its account that often (`SecurityStampValidatorOptions` in `Program.cs`).

**Privacy:** a member's email (which is also their Identity user name) is never shown to visitors or other members. Only `/api/auth/me` (your own) and the owner's `/api/members` return it; everything other people see shows the display name, which can't contain @ (`Data/DisplayNames.cs`). A handle (`Data/Handles.cs`) is chosen by the member, can only hold letters, numbers and `_`, and can't be the part of their email before the @. A picture (`Data/Avatars.cs`) is a key from the site's own list of icons and colours, or an uploaded photo whose address is a random code (`Data/MemberPhotos.cs`), so it gives nothing away about the account either. Photos are stored in the database (`member_photos`), since Render's disk doesn't keep files. No endpoint tells a stranger whether an email has an account: signing up with a taken email answers like a new one, and the account's owner gets an email instead (their confirmation link again if it isn't confirmed yet, or "You already have an account" with links to sign in and reset the password). The full rule is in CLAUDE.md.

The owner never has to confirm or wait: the API marks that account confirmed and approved each time it starts. Accounts made before approval existed were all marked confirmed and approved by the migration that added it.

**Emails** go through `IMailer` (`Services/Mailer.cs`), and their text is in `Services/Emails.cs`. With a Resend API key they're sent through [Resend](https://resend.com)'s HTTP API (`Services/ResendMailer.cs`); Render's free plan blocks the SMTP ports, so it's HTTPS, with no package. Without a key they're only written to the log: in full on your computer, so you can click the links from the console, and only the subject on Render. A failed send is logged with Resend's reason (not the address) and never fails the request: the person can ask for the email again.

`Resend:ApiKey` is a secret, a key with sending access to tancheeyang.com only:

- **Render:** add `Resend__ApiKey` under Environment
- **Your computer**, only to send real emails while testing: `dotnet user-secrets set "Resend:ApiKey" "<key>"`, and `dotnet user-secrets remove "Resend:ApiKey"` to go back to the console

`Resend:From` is the sender, `Tan Chee Yang <no-reply@tancheeyang.com>` in `appsettings.json`. The domain is verified in Resend with three DNS records in Cloudflare (MX and TXT on `send`, TXT on `resend._domainkey`). With a key but no sender, the API refuses to start. The free plan sends up to 100 emails a day and 3,000 a month.

Secrets never go in this repo. The database connection string (`ConnectionStrings:Default`) comes from:

- **Render:** the `ConnectionStrings__Default` environment variable, pointing at Neon's `production` branch
- **Your computer:** .NET user secrets, pointing at Neon's `development` branch

You can paste Neon's `postgresql://` URL as it is. `Data/DatabaseUrl.cs` converts it for Npgsql.

## Database

Neon branches work like git branches for the database: `development` is a copy of `production`, so local testing never touches live data.

Every table and column name is in snake_case, Identity's account tables included: `AppDbContext` renames them from Identity's own names (`AspNetUsers` becomes `asp_net_users`). So SQL in Neon's editor needs no quotes, e.g. `select email from asp_net_users;`

Migrations run automatically when the app starts. After changing a model, create a new migration:

```bash
dotnet ef migrations add <Name>
```

## Run it locally

First time only: install the EF Core tool and save your development connection string.

```bash
dotnet tool install --global dotnet-ef --version 10.0.15
dotnet user-secrets set "ConnectionStrings:Default" 'postgresql://...'
```

Then:

```bash
dotnet run
```

The API starts on http://localhost:5016.

Or with Docker:

```bash
docker build -t cy-personal-website-api .
docker run -p 8080:8080 cy-personal-website-api
```

## Copyright

© 2026 Tan Chee Yang. All rights reserved.
This code is public so you can see how the API is built. It isn't licensed for reuse.
