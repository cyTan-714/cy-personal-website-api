# CyPersonalWebsite.Api: notes for Claude Code

The API for my personal site and its exercise tracker: ASP.NET Core minimal APIs on .NET 10, EF Core with Npgsql (PostgreSQL), cookie sign-in. The React site is a separate repo, cy-personal-website.

## Git: hands off
- Never run git commit, push, merge, rebase, reset or tag, and never create, merge or close a pull request. I review the changes, commit, merge and deploy myself in GitHub Desktop.
- Reading is fine: git status, git diff, git log.
- When a part is done, give me a commit message to paste. Leave out Co-Authored-By and Claude-Session lines.

## How we work
- I'm a PHP/Laravel developer learning C#/.NET. We build in numbered parts on the branch I name, one commit per part. API parts ship before the site parts that use them, and stay backward compatible so the live site keeps working.
- End each part with: what changed, explained with Laravel comparisons; steps for me to check it (requests to add to CyPersonalWebsite.Api.http); the commit message; and a short "try it yourself" exercise.
- Run `dotnet build` before calling a part done. Ask before adding a migration or a NuGet package.
- Free tiers only: nothing that can charge me.
- Secrets live in Render settings or .NET user secrets. Never put a secret, or the site owner's email (Site:OwnerEmail), in appsettings or anywhere in the repo.
- Design for many members, not just the site's owner (me).
- Keep each file's line endings as they are (CRLF).
- Update the README's endpoint table when an endpoint changes.
- Error messages have codes for the site's translations (Endpoints/ErrorCodes.cs, matched by the English text). When you add or change a message, add or change its line there, and tell me the site needs the matching apiErrors text in en.json and zh.json.
- Emails come in the member's language (AppUser.Language, en or zh): a new or changed email needs its Chinese version in Services/Emails.cs too.

## Member privacy: a MUST rule
- Never show a member's email address to anyone but the site's owner and the member themself, and never let anyone else find it out. Visitors and other members must not see it, receive it or be able to guess it: not in an API response, a page, a share card, an error message, a log anyone else can read, or an email to someone else.
- The username is the email (Identity's UserName), so this rule covers it too.
- Only two places may return an email: GET /api/auth/me (your own account) and the owner-only /api/members endpoints. Anywhere else that shows a person uses their display name, or nothing ("A member" on the site), never their email, username or anything made from the email (such as the part before the @).
- Never put a whole AppUser, or its Email or UserName, in a response other people get. Select only the fields you need, the way PlaceSessionEndpoints selects just Id and DisplayName.
- No endpoint may tell a stranger whether an email has an account. Sign-up, sign-in, confirmation and password reset all answer the same either way; only the address's owner hears about it, by email.
- Display names can't contain @ (Data/DisplayNames.cs), so nobody shows their email by mistake. Handles (/u/handle, Data/Handles.cs) are chosen by the member, never made from their email: only letters, numbers and _, and never the part of their email before the @. Pictures (Data/Avatars.cs) are keys from the site's own list of icons and colours, or an uploaded photo (Data/MemberPhotos.cs) whose address is a random code, never the member's id or anything from their account. Photos are public like display names; the owner can remove one (DELETE /api/members/{id}/photo).
- Check this rule in every part that touches accounts, users or anything other people can see.
