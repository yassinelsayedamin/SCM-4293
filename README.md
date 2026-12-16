# SCM-4293 – Equipment Rental Microservices

## 1. Project Overview

This project implements an Equipment Rental Management System using a microservices architecture.

The system consists of two independent services:

- **ServiceA:** Manages rental transactions and provides REST, SOAP, and WebSocket APIs.
- **ServiceB:** Manages rental credit capacity and exposes gRPC operations.

ServiceA communicates with ServiceB through gRPC to reserve, adjust, release, and retrieve rental credits.

## 2. Technologies Used

- C# and .NET 11
- ASP.NET Core Minimal APIs
- gRPC
- SOAP using SoapCore
- WebSocket
- JWT Authentication
- Docker and Docker Compose
- Kubernetes
- GitHub Actions

## 3. System Architecture

```text
                 Client
                   |
                   v
          +------------------+
          |     ServiceA     |
          |                  |
          | REST API         |
          | SOAP API         |
          | WebSocket        |
          | JWT Authentication|
          +------------------+
                   |
                   | gRPC
                   v
          +------------------+
          |     ServiceB     |
          |                  |
          | Rental Credits   |
          | Capacity Manager |
          +------------------+
```

## 4. Rental Credit Calculation

Rental credits are calculated using:

**Credits = Quantity × Rental Days**

Rules:
- Quantity must be greater than zero.
- Rental duration must be between 1 and 4 days.
- A rental cannot be created if sufficient credits are unavailable.

Initial resource capacities:

| Resource ID | Total Capacity |
|---|---:|
| 4293-R1 | 4313 |
| 4293-R2 | 4318 |
| 4293-R3 | 4323 |

## 5. ServiceA – REST API

Base URL:

`http://localhost:5029`

### Authentication

| Method | Endpoint | Description |
|---|---|---|
| POST | `/api/auth/login` | Generate a JWT token |

Demo credentials:

- Username: `admin`
- Password: `admin123`

Protected rental endpoints require:

`Authorization: Bearer YOUR_JWT_TOKEN`

### Rental Operations

| Method | Endpoint | Description |
|---|---|---|
| GET | `/api/rentals` | Retrieve all rentals |
| GET | `/api/rentals/{id}` | Retrieve a rental by ID |
| POST | `/api/rentals` | Create a rental |
| PUT | `/api/rentals/{id}` | Update a rental |
| DELETE | `/api/rentals/{id}` | Delete a rental |

### Create Rental Example

Request:

```json
{
  "resourceId": "4293-R1",
  "quantity": 2,
  "days": 3
}
```

Expected credits:

`2 × 3 = 6`

## 6. ServiceB – gRPC API

ServiceB runs on:

`http://localhost:5099`

The gRPC service provides the following operations:

| RPC Method | Description |
|---|---|
| GetAvailability | Retrieve resource capacity |
| ReserveCredits | Reserve rental credits |
| AdjustReservation | Adjust an existing reservation |
| ReleaseCredits | Release reserved credits |

ServiceB validates available capacity and prevents invalid reservation operations.

## 7. SOAP API

SOAP endpoint:

`http://localhost:5029/AvailabilityService.asmx`

WSDL:

`http://localhost:5029/AvailabilityService.asmx?wsdl`

The SOAP service provides a read-only availability operation:

`GetAvailability`

It retrieves resource availability through ServiceB using gRPC.

## 8. WebSocket Notifications

WebSocket endpoint:

`ws://localhost:5029/ws`

Clients can subscribe to rental notifications.

Supported events:

- `RentalCreated`
- `RentalUpdated`
- `RentalDeleted`

Notifications are broadcast after successful rental operations.

## 9. Running with Docker Compose

Make sure Docker Desktop is running.

Create a `.env` file in the project root containing:

```env
JWT_SECRET=YOUR_PRIVATE_SECRET_KEY
```

Do not upload this file to GitHub.

Build and start the services:

```cmd
docker compose up --build
```

ServiceA:

`http://localhost:5029`

ServiceB:

`http://localhost:5099`

To stop the containers:

```cmd
docker compose down
```

## 10. Kubernetes Deployment

The Kubernetes manifests are located in the `k8s` directory.

Create the namespace:

```cmd
kubectl apply -f k8s/namespace.yaml
```

Create the JWT Secret:

```cmd
kubectl create secret generic jwt-secret --from-literal=JWT_SECRET=YOUR_PRIVATE_SECRET_KEY -n scm-4293
```

Deploy ServiceB:

```cmd
kubectl apply -f k8s/serviceb-deployment.yaml
kubectl apply -f k8s/serviceb-service.yaml
```

Deploy ServiceA:

```cmd
kubectl apply -f k8s/servicea-deployment.yaml
kubectl apply -f k8s/servicea-service.yaml
```

Check the deployments:

```cmd
kubectl get deployments -n scm-4293
kubectl get pods -n scm-4293
kubectl get services -n scm-4293
```

Access ServiceA locally using port forwarding:

```cmd
kubectl port-forward service/servicea 5029:5029 -n scm-4293
```

Keep the port-forward terminal running while accessing the service.

## 11. CI/CD Pipeline

GitHub Actions is configured to run automatically on pushes and pull requests targeting the `main` branch.

The workflow performs:

1. Repository checkout.
2. .NET SDK setup.
3. Dependency restoration.
4. Release configuration build.

Workflow file:

`.github/workflows/ci.yml`

## 12. Project Structure

```text
SCM-4293/
│
├── .github/
│   └── workflows/
│       └── ci.yml
│
├── ServiceA/
│   ├── Clients/
│   ├── Protos/
│   ├── Services/
│   ├── Soap/
│   ├── Dockerfile
│   └── Program.cs
│
├── ServiceB/
│   ├── Protos/
│   ├── Services/
│   ├── Dockerfile
│   └── Program.cs
│
├── k8s/
│   ├── namespace.yaml
│   ├── servicea-deployment.yaml
│   ├── servicea-service.yaml
│   ├── serviceb-deployment.yaml
│   └── serviceb-service.yaml
│
├── docker-compose.yml
├── test_websocket.py
└── README.md
```

## 13. Testing

The following integration checks have been performed:

- REST rental creation, retrieval, update, and deletion.
- gRPC availability and reservation operations.
- SOAP availability request.
- JWT login and protected REST endpoints.
- WebSocket connection and rental creation notifications.
- Docker Compose service communication.
- Kubernetes deployment and service availability.
- GitHub Actions build workflow.

## 14. Repository

GitHub Repository:

https://github.com/yassinelsayedamin/SCM-4293

---

**Project:** SCM-4293  
**System:** Equipment Rental / Rental Credits  
**Architecture:** Microservices