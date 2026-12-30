# LiveChat

LiveChat is a real-time customer support chat application with separate user and administrator workspaces.

## Features

- Admin dashboard for multiple concurrent conversations, online users, assignment, and session closure
- Real-time messaging with sent and seen status
- User-configurable message length and chat duration
- Image, document, and voice message uploads for users and admins
- Automatic closure after one minute without a user response, with a system notice shown to the user

## Technology

- ASP.NET Core 10 Web API with SignalR
- Angular 22 client served by Nginx
- SQL Server 2022 with Entity Framework Core migrations
- Docker Compose for local deployment

## Run with Docker Compose

Requirements: Docker Desktop with the Linux container engine and Docker Compose.

```powershell
Copy-Item .env.example .env
notepad .env
```

Set `MSSQL_SA_PASSWORD`, `JWT_SECRET_KEY`, and `ADMIN_PASSWORD` to strong values. The default admin email is `admin@livechat.local`; change `ADMIN_EMAIL` if desired. Keep `.env` private. If you already have a SQL data volume, keep its existing `MSSQL_SA_PASSWORD` unless you intend to reset or reconfigure that database.

Build and start the app:

```powershell
docker-compose up --build
```

Open [http://localhost:8080](http://localhost:8080). Sign in as the admin using `ADMIN_EMAIL` and `ADMIN_PASSWORD` from `.env`, or create a user account from the registration page.

The API applies EF Core migrations at startup and creates the bootstrap admin if that email is not already present. SQL data and chat attachments are stored in Docker volumes.

To use the published images instead of building them from source:

```powershell
docker-compose pull
docker-compose up -d --no-build
```

Stop the app while preserving data:

```powershell
docker-compose down
```

`docker-compose down -v` removes the SQL and attachment volumes.

## Docker Hub images

- API: [mahmoudamr2/livechat-api](https://hub.docker.com/r/mahmoudamr2/livechat-api)
- Client: [mahmoudamr2/livechat-client](https://hub.docker.com/r/mahmoudamr2/livechat-client)

Both images use the `latest` tag. The client container serves the Angular app and proxies `/api` and `/hubs/chat` to the API container.

## Main paths

- `src/LiveChat.Api` — HTTP API, SignalR hub, lifecycle worker, and controllers
- `src/LiveChat.Application` — application interfaces and DTOs
- `src/LiveChat.Domain` — chat entities and enums
- `src/LiveChat.Infrastructure` — EF Core, Identity, authentication, and services
- `client/live-chat-client` — Angular application
- `docker-compose.yml` — SQL Server, API, and client services
