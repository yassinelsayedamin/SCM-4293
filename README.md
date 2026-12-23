# SCM-4293 Equipment Rental and Rental Credits

Assignment 4293 implements an equipment rental API with capacity reservations.
The project targets .NET 11 and uses ASP.NET Core Minimal APIs, gRPC, SoapCore,
WebSockets, JWT, Docker Compose, Kubernetes, GitHub Actions, and xUnit.

## Architecture

```text
Client -- REST / SOAP / WebSocket --> ServiceA (port 5029)
                                         |
                                         +-- gRPC --> ServiceB (port 5099)
```

ServiceA handles authentication, rental transactions, SOAP availability, and
resource-filtered WebSocket notifications. ServiceB owns capacity and active
reservations. ServiceB serializes reservation operations with a lock.

Initial capacity:

| Resource | Capacity |
| --- | ---: |
| 4293-R1 | 4313 |
| 4293-R2 | 4318 |
| 4293-R3 | 4323 |

Credits equal `quantity * days`. Quantity must be positive, duration must be
1–4 days, and insufficient capacity rejects a reservation. Release of an
unknown or already released reservation fails. Adjustments apply only the
difference from the previous reservation.

## Prerequisites and local setup

- .NET SDK 11.0
- Docker Desktop for container work
- kubectl and a Kubernetes context for cluster work
- Python 3.10+ and `websockets` for the interactive WebSocket client

Key dependency versions are pinned in the project files:

| Dependency | Version |
| --- | ---: |
| .NET SDK / ASP.NET Core | 11.0 |
| JWT bearer and OpenAPI packages | 11.0.1 |
| Swashbuckle.AspNetCore (Swagger UI) | 11.0.1 |
| gRPC ASP.NET Core | 2.64.0 |
| gRPC .NET client | 2.85.0 |
| Google.Protobuf | 3.37.0 |
| Grpc.Tools | 2.86.0 |
| SoapCore | 1.2.1.18 |
| System.ServiceModel.Primitives | 10.1.0 |
| xUnit | 2.9.3 |

Set a private development key in Windows CMD (use at least 32 bytes):

```cmd
set JWT_SECRET=replace-with-a-private-random-development-key
set SERVICEB_GRPC_URL=http://localhost:5099
```

Local `dotnet run` uses the Development environment and reads the demo login
accounts from `ServiceA/appsettings.Development.json`. The HTML login form
does not contain a saved password. Production runs do not load these demo
accounts and require the four `AUTH_*` environment variables listed below.

Start ServiceB in one CMD window and ServiceA in another:

```cmd
dotnet run --project ServiceB --urls http://localhost:5099
dotnet run --project ServiceA --urls http://localhost:5029
```

Restore, build, and run tests:

```cmd
dotnet restore SCM-4293.slnx
dotnet build SCM-4293.slnx --configuration Release
dotnet test SCM-4293.slnx --configuration Release
```

The test project contains 28 xUnit cases covering credit calculations,
quantity/duration validation, gRPC reservation, adjustment, insufficient
capacity, duplicate release, REST CRUD and OpenAPI, Swagger UI route/schema and
Bearer authorization metadata, JWT expiry and role checks, SOAP response
mapping/faults, WebSocket authentication/subscriptions, resource isolation, and
all three notification types. Live integration tests start the actual ServiceA
and ServiceB processes with isolated ports and state. Compose and Kubernetes
smoke checks are recorded in `docs/evidence/`.

## Configuration and authentication

| Variable | Purpose |
| --- | --- |
| `JWT_SECRET` | Required signing key, minimum 32 bytes |
| `SERVICEB_GRPC_URL` | ServiceB address; local default is `http://localhost:5099` |
| `AUTH_ADMIN_USERNAME` / `AUTH_ADMIN_PASSWORD` | Production Admin login credentials |
| `AUTH_USER_USERNAME` / `AUTH_USER_PASSWORD` | Production User login credentials |

Issuer and audience are `SCM-4293` and `SCM-4293-Clients`. Tokens validate
signature, issuer, audience, and expiry. Rental create/read routes require a
valid bearer token. PUT and DELETE require the `Admin` role. Demo-only login
Development-only accounts are `admin` / `admin123` (Admin) and
`user` / `user123` (User), stored in the Development settings file. They are
for local assignment testing only and must not be used in production.

Login:

```cmd
curl -X POST http://localhost:5029/api/auth/login -H "Content-Type: application/json" -d "{\"username\":\"user\",\"password\":\"user123\"}"
```

Use the returned token as `Authorization: Bearer TOKEN`. A valid User token is
expected to receive HTTP 403 on PUT and DELETE; missing or invalid tokens
receive HTTP 401 on protected routes.

## REST API

| Method | Path | Access | Result |
| --- | --- | --- | --- |
| POST | `/api/auth/login` | Public | JWT or 401 |
| GET | `/api/rentals` | Authenticated | All in-memory rentals |
| GET | `/api/rentals/{id}` | Authenticated | Rental or 404 |
| POST | `/api/rentals` | Authenticated | Create, 201; invalid input 400; rejected capacity 409 |
| PUT | `/api/rentals/{id}` | Admin | Adjust, 200; invalid input 400; missing 404 |
| DELETE | `/api/rentals/{id}` | Admin | Release and delete, 200; missing 404 |
| GET | `/test-availability/{resourceId}` | Authenticated diagnostic | ServiceB availability |
| GET | `/health` | Public health check | Healthy status |

Create body:

```json
{"resourceId":"4293-R1","quantity":2,"days":3}
```

This reserves 6 credits. OpenAPI JSON is available at `/openapi/v1.json` in
Development. Swagger UI is also available in Development at
`http://localhost:5029/swagger`; it uses the same REST endpoint metadata and
does not expose the signing key or login credentials.

### Test REST endpoints with Swagger

Start ServiceB and ServiceA using the local setup commands above, then open
`http://localhost:5029/swagger`. Expand `POST /api/auth/login`, choose **Try it
out**, and submit the Development credentials shown in the authentication
section (or the runtime-configured credentials for your environment). Copy the
`token` value from the 200 response. Click **Authorize**, paste only that token
(do not add a `Bearer ` prefix), and confirm. Swagger sends it as
`Authorization: Bearer <token>` for protected calls.

Use the protected availability and rental endpoints to inspect capacity and
create/read rentals. The User role can call authenticated read/create
operations. `PUT /api/rentals/{id}` and `DELETE /api/rentals/{id}` require an
Admin token; a valid User token receives HTTP 403. `GET /health` and login
remain callable without authorization even though Swagger provides the Bearer
Authorize control for the API.

## gRPC API

ServiceB exposes `GetAvailability`, `ReserveCredits`, `AdjustReservation`, and
`ReleaseCredits` from `ServiceB/Protos/rental_credits.proto`. The local gRPC
endpoint is `http://localhost:5099`; Compose and Kubernetes use the DNS name
`serviceb:5099`.

## SOAP availability

ServiceA exposes read-only `GetAvailability` at
`http://localhost:5029/AvailabilityService.asmx`. WSDL is at
`http://localhost:5029/AvailabilityService.asmx?wsdl`. Availability is fetched
from ServiceB over gRPC.

## WebSocket notifications

Connect to `ws://localhost:5029/ws?access_token=JWT`. The client must send a
subscription message before receiving events:

```json
{"action":"subscribe","resourceId":"4293-R1"}
```

The server replies with a `subscribed` acknowledgement. Invalid JSON, unknown
resources, or an unavailable ServiceB return an error message. A connection
can change its subscription by sending another subscribe message. Successful
create, update, and delete operations produce `RentalCreated`, `RentalUpdated`,
and `RentalDeleted` events with `transactionId`, `resourceId`, `eventType`, and
`remainingCapacity`. Events are filtered by resource.

Interactive client (token is prompted at runtime, not stored in the file):

```cmd
py -m pip install websockets
py test_websocket.py
```

## Docker Compose

Create an untracked `.env` file with a private value for `JWT_SECRET`, then:

```cmd
docker compose build
docker compose up -d
docker compose ps
docker compose logs servicea serviceb
```

ServiceA is published on port 5029 and ServiceB on 5099. Compose configures
ServiceA to use `http://serviceb:5099` and waits for ServiceB’s TCP health
check before starting ServiceA. Both containers have TCP health checks. Stop
this project with `docker compose down`; this project does not define persistent
volumes.

## Kubernetes

Build the versioned images and make them available to the selected cluster
(for Docker Desktop, build them locally):

```cmd
docker build -t scm-4293-servicea:1.0.1 ServiceA
docker build -t scm-4293-serviceb:1.0.1 ServiceB
kubectl apply -f k8s/namespace.yaml
kubectl apply -f k8s/serviceb-deployment.yaml
kubectl apply -f k8s/serviceb-service.yaml
kubectl apply -f k8s/servicea-deployment.yaml
kubectl apply -f k8s/servicea-service.yaml
kubectl rollout status deployment/serviceb -n scm-4293
kubectl rollout status deployment/servicea -n scm-4293
kubectl get pods,services -n scm-4293
kubectl port-forward service/servicea 5029:5029 -n scm-4293
```

Windows CMD can create/update the runtime Secret and apply the manifests with
`scripts\deploy-k8s.cmd`. For an assignment test cluster, set these variables
in that CMD window first:

```cmd
set JWT_SECRET=replace-with-a-private-random-key-of-at-least-32-bytes
set AUTH_ADMIN_USERNAME=admin
set AUTH_ADMIN_PASSWORD=admin123
set AUTH_USER_USERNAME=user
set AUTH_USER_PASSWORD=user123
call scripts\deploy-k8s.cmd
```

The listed accounts are for local assignment testing only. Production
deployments must provide unique credentials through a managed Secret workflow;
do not use these demo values. Secret values are not stored in repository files.

ServiceA reads its signing key from the Kubernetes Secret and reaches ServiceB
at `serviceb:5099`. ServiceA has HTTP readiness and liveness probes; ServiceB
has TCP probes. To demonstrate pod replacement, run
`kubectl rollout restart deployment/servicea -n scm-4293`, then check rollout
status and Ready pods. Do not delete the namespace to clean up unrelated
workloads; remove only these deployments/services if needed.

## CI/CD

`.github/workflows/ci.yml` runs on pushes and pull requests targeting `main`,
and can also be started manually from GitHub Actions.
It restores, builds Release, runs tests, then builds both Docker images tagged
with the commit SHA. It does not publish images or deploy to Kubernetes because
no registry/deployment credentials are configured.

## Reset and troubleshooting

ServiceA transaction data and ServiceB reservations are held in process memory;
restart both services to reset them. If ServiceA reports a gRPC failure, check
that ServiceB is listening on 5099 and `SERVICEB_GRPC_URL` is correct. A missing
or short `JWT_SECRET` prevents ServiceA startup. SOAP WSDL and WebSocket access
require ServiceA to be running; WebSocket access also requires a valid JWT.

## Project files and references

The solution is `SCM-4293.slnx`; source is in `ServiceA`, `ServiceB`, and
`SCM4293.Tests`; container definitions are the two service Dockerfiles and
`docker-compose.yml`; Kubernetes definitions are in `k8s/`.

External dependencies are declared in the project files. Protocol definitions
are maintained locally in `ServiceA/Protos/rental_credits.proto` and
`ServiceB/Protos/rental_credits.proto`.

Repository: [github.com/yassinelsayedamin/SCM-4293](https://github.com/yassinelsayedamin/SCM-4293).
Dependencies are restored from NuGet; no external application source files
were copied into this project.

Submission evidence checklist: [`docs/evidence/CHECKLIST.md`](docs/evidence/CHECKLIST.md).
