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
