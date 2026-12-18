# ShopFloor

[![build](https://github.com/JanekBoron/ShopFloor/actions/workflows/build.yml/badge.svg)](https://github.com/JanekBoron/ShopFloor/actions/workflows/build.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-4169E1?logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-2496ED?logo=docker&logoColor=white)

**Production monitoring backend for a manufacturing shop floor, built with ASP.NET Core (.NET 10).**

Machines on production lines report events: completed cycles, downtime and scrapped parts. ShopFloor collects those events and calculates **OEE** (Overall Equipment Effectiveness) per line and shift:

> **OEE = Availability × Performance × Quality**

The idea comes from my work on Manufacturing Execution Systems (MES), where OEE is one of the key metrics for production teams.

## Status

The project is in early development. Planned milestones:

- [x] Web API skeleton: production lines, EF Core with PostgreSQL, Docker Compose, CI
- [x] Machines and work orders
- [x] Machine simulator publishing events to RabbitMQ, idempotent consumer with a dead-letter queue
- [x] OEE calculation per line and shift
- [ ] Transactional outbox
- [ ] Observability with OpenTelemetry
- [ ] Live dashboard with SignalR
- [ ] Authentication with JWT

## Architecture

```mermaid
flowchart LR
    Sim["Machine Simulator<br/>(worker)"]
    Bus{{"RabbitMQ"}}
    Api["ShopFloor.Api<br/>(ASP.NET Core)"]
    Db[("PostgreSQL")]
    Dash["Dashboard<br/>(SignalR, planned)"]

    Sim -- machine events --> Bus
    Bus --> Api
    Api --> Db
    Api -. live updates .-> Dash
    Sim -. list of machines .-> Api
```

Machine events are delivered at least once and stored exactly once:

- The simulator waits for RabbitMQ to confirm each message and sends it again if it does not.
- The API acknowledges a message only after the event is in the database. While the database is down, messages wait in the queue.
- The sender assigns the event id, which is the primary key of the events table, so a message delivered twice is stored once.
- Messages that can never be stored (malformed, unknown machine) go to a dead-letter queue instead of blocking the rest.

OEE is calculated from the stored events on every request, so events that arrive late are included automatically:

- Downtime that began before the shift, or never ended, is cut to the shift. A produced part ends a downtime whose end was never reported.
- A line's OEE adds up the times of its machines instead of averaging their percentages.
- Shifts follow the plant's time zone (`Plant:TimeZone`), including the 7 and 9 hour night shifts when the clocks change.
- Events are streamed from the database through a calculation that keeps only a few numbers in memory.

## Tech stack

| Area | Technologies |
| --- | --- |
| API | ASP.NET Core minimal APIs, built-in validation, ProblemDetails, OpenAPI with Scalar |
| Data | Entity Framework Core 10, PostgreSQL (Npgsql) |
| Messaging | RabbitMQ (topic exchange, quorum queues, dead-letter queue), RabbitMQ.Client |
| Testing | xUnit v3, `WebApplicationFactory`, Testcontainers (real PostgreSQL and RabbitMQ in Docker) |
| Tooling | Docker, Docker Compose, GitHub Actions, central package management |

## Project structure

```
src/
  ShopFloor.Domain/                domain model (no framework dependencies)
  ShopFloor.Contracts/             messages shared by the API and the simulator
  ShopFloor.Api/                   HTTP API, RabbitMQ consumer, EF Core persistence, grouped by feature
  ShopFloor.Simulator/             worker that plays the machines and publishes their events
tests/
  ShopFloor.Domain.Tests/          unit tests for domain rules
  ShopFloor.Simulator.Tests/       unit tests for machine behavior and the message format
  ShopFloor.Api.IntegrationTests/  API tests against PostgreSQL and RabbitMQ in containers
```

## Running locally

Requirements: Docker. For development without containers you also need the .NET 10 SDK.

**Everything in Docker:**

```bash
docker compose up --build
```

The API starts on http://localhost:8080 and applies database migrations on startup. API reference: http://localhost:8080/scalar. RabbitMQ management: http://localhost:15672 (`shopfloor` / `shopfloor`).

Add a line and a machine, and within 30 seconds the simulator starts it. Its events appear under `/api/machines/{id}/events`.

**API from the IDE, database and RabbitMQ in Docker:**

```bash
docker compose up -d postgres rabbitmq
dotnet run --project src/ShopFloor.Api
dotnet run --project src/ShopFloor.Simulator   # in a second terminal
```

The API starts on http://localhost:5020. Example requests are in [`ShopFloor.Api.http`](src/ShopFloor.Api/ShopFloor.Api.http).

**Visual Studio 2026:**

Open `ShopFloor.slnx`, then pick a startup project:

- `ShopFloor.Api` with the `http` profile runs the API on your machine (start the infrastructure first with `docker compose up -d postgres rabbitmq`). Fastest for day-to-day debugging. Add `ShopFloor.Simulator` as a second startup project to get machine events.
- `docker-compose` runs everything in containers with the debugger attached.

Both open the Scalar API reference in the browser. Tests run from Test Explorer.

## Tests

```bash
dotnet test --solution ShopFloor.slnx
```

Integration tests need a running Docker engine: Testcontainers starts throwaway PostgreSQL and RabbitMQ instances for them.

## API

| Method | Endpoint | Description |
| --- | --- | --- |
| `GET` | `/health` | Health check, including the database connection |
| `GET` | `/api/lines` | List production lines |
| `GET` | `/api/lines/{id}` | Get a production line |
| `POST` | `/api/lines` | Create a production line (`409` if the code is taken) |
| `GET` | `/api/lines/{lineId}/machines` | List the machines on a line |
| `POST` | `/api/lines/{lineId}/machines` | Add a machine with its ideal cycle time (`409` if the code is taken on that line) |
| `GET` | `/api/machines` | List all machines |
| `GET` | `/api/machines/{id}` | Get a machine |
| `GET` | `/api/machines/{id}/events?limit=` | Latest events of a machine, newest first |
| `GET` | `/api/lines/{lineId}/oee/shifts/{date}/{shift}` | OEE of a line and its machines in a shift: `Morning` (06-14), `Afternoon` (14-22) or `Night` (22-06) |
| `GET` | `/api/lines/{lineId}/oee?from=&to=` | The same for any period of up to 7 days |
| `GET` | `/api/work-orders?lineId=&status=` | List work orders, optionally filtered by line and status |
| `GET` | `/api/work-orders/{id}` | Get a work order |
| `POST` | `/api/work-orders` | Create a work order (`409` if the number is taken) |
| `POST` | `/api/work-orders/{id}/start` | Start a planned order (`409` if another order is already running on the line) |
| `POST` | `/api/work-orders/{id}/complete` | Complete an order in progress |
| `POST` | `/api/work-orders/{id}/cancel` | Cancel a planned or running order |

Work orders follow a simple state machine: `Planned → InProgress → Completed`, and `Planned` or `InProgress → Cancelled`. A line runs at most one work order at a time; a partial unique index in PostgreSQL enforces this even under concurrent requests.

## License

[MIT](LICENSE)
