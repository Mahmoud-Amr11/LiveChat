# Run LiveChat with Docker Compose

1. Copy `.env.example` to `.env` and replace the SQL Server, JWT, and admin passwords.
2. Build and start the services with `docker compose up --build`.
3. Open `http://localhost:8080` and sign in with `ADMIN_EMAIL` and `ADMIN_PASSWORD` from `.env`.
4. Stop the services with `docker compose down`. Database and attachment data stay in named volumes. Use `docker compose down -v` only when you intend to erase them.

The client is served by Nginx. It proxies `/api` and `/hubs/chat` to the API container, so browser traffic uses the same origin. EF Core migrations run when the API starts. The bootstrap admin is created on first startup and is not automatically promoted if that email already exists without the Admin role.

Published images are available as `mahmoudamr2/livechat-api:latest` and `mahmoudamr2/livechat-client:latest`. Copy `.env.example` to `.env`, set the required SQL Server, JWT, and admin passwords, then run `docker-compose up -d` from this repository.
