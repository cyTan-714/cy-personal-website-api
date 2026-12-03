# cy-personal-website-api

The backend for my personal website, [tancheeyang.com](https://tancheeyang.com). The frontend lives in [cy-personal-website](https://github.com/cyTan-714/cy-personal-website).

It runs at **https://api.tancheeyang.com**. Right now it handles the site's Ping button, user accounts and visitor stats, and it will grow into the backend for my exercise tracker.

## Tech stack

- ASP.NET Core (.NET 10) with minimal APIs
- PostgreSQL on Neon's free plan, with Entity Framework Core and migrations
- Accounts with ASP.NET Core Identity, signed in with a secure cookie
- Docker, using a multi-stage build
- Hosted on Render's free plan, deployed automatically on every push to `main`

## Endpoints

| Method | Path | Returns |
|---|---|---|
| GET | `/` | Plain text: "My API is running" |
| GET | `/api/hello` | JSON with a `message` and the server's current UTC time (`serverTime`) |
| POST | `/api/pings` | Saves a ping and returns the same JSON plus `pingCount`, the total so far. Limited to 30 requests a minute |
| GET | `/api/auth/registration` | `{ "open": true }` or `{ "open": false }`: whether sign-up is open |
| POST | `/api/auth/register` | Creates an account, only while sign-up is open (`Auth:AllowRegistration`) |
| POST | `/api/auth/login` | Signs in and sets the login cookie. Limited to 10 attempts a minute; 5 wrong passwords lock the account for 5 minutes |
| POST | `/api/auth/logout` | Signs out |
| GET | `/api/auth/me` | The signed-in user's email and display name, or 401 |
| POST | `/api/events` | Records a page view or a click, e.g. `{ "name": "page_view", "path": "/projects" }`. Only known event names; limited to 120 a minute |
| GET | `/api/stats?days=30` | Visits and page views per day, top pages, referrers and clicks. Signed-in only |

## Visitor stats

The site sends an event for each page view and for a few clicks (resume download, email, GitHub and LinkedIn links, the Ping button). Each event keeps only its name, the page, the website the visit came from (on its first page) and the time. No IP addresses, no cookies and no browser details are stored, and bots and my own signed-in visits aren't counted. Days are counted in Malaysian time.

## Configuration

`AllowedOrigins` in `appsettings.json` lists the websites that may call the API from a browser (CORS).

`Auth:AllowRegistration` opens or closes sign-up. It's `false` in `appsettings.json`, so the live API never accepts sign-ups by accident, and `true` in `appsettings.Development.json` for testing on your computer. To open it on Render, add `Auth__AllowRegistration` = `true` under Environment.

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
