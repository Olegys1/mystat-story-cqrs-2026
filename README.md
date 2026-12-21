# Story API

ASP.NET Core API for collaborative stories with branches, contributions, votes, timed rounds, reputation, merge requests, and SignalR events.

Run with:

```sh
dotnet run --project StoryApi
```

Data is stored in a local SQLite database. A contribution is accepted at a vote score of five. The round worker accepts the highest scoring pending contribution when a round ends. Authors need one reputation point to request a merge. A merge requires two approvals.

Main endpoints:

- `GET /stories`
- `POST /stories`
- `GET /stories/{id}/branches`
- `POST /branches/{id}/fork`
- `GET /branches/{id}/parts`
- `POST /branches/{id}/parts`
- `POST /parts/{id}/votes`
- `POST /branches/{id}/rounds`
- `POST /branches/{id}/merges`
- `POST /merges/{id}/votes`
- `/events` for SignalR clients
