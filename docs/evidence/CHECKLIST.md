# Submission evidence checklist

The folder contains genuine .NET build/test logs, Compose validation and
container smoke output, and Kubernetes rollout and smoke output. Screenshots
must be captured manually from the running applications and GitHub Actions:

The Compose and Kubernetes success logs are from image version `1.0.0`. The
security update targets `1.0.1`; Docker Desktop stopped during that build, so
rebuild/redeploy and recapture those checks after Docker Desktop is available.

On 2026-12-20, the final verification was repeated against commit `c493898`.
The Release build succeeded with 0 warnings and 0 errors; all 27 tests passed.
The genuine 1.0.1 Compose build attempt is recorded in
`docker-build-1.0.1-verification.log` and failed because the Docker Desktop
engine named pipe was unavailable. Kubernetes resource inspection is recorded
in `kubernetes-1.0.1-verification.log` and failed because the existing
`docker-desktop` API at `127.0.0.1:2883` refused connections. Therefore no
1.0.1 container or Kubernetes health/endpoint checks were possible in this
session.

1. Release build and test output showing zero build errors and test totals.
2. REST login and rental create/read/update/delete, with tokens and passwords
   hidden from the screenshot.
3. A normal user receiving HTTP 403 for PUT and DELETE, and an unauthenticated
   request receiving HTTP 401.
4. SOAP WSDL and an availability response, plus a SOAP fault for an invalid
   resource ID.
5. WebSocket subscription acknowledgement and one create, update, and delete
   event; show separate R1/R2 clients to demonstrate resource filtering.
6. Docker Compose containers healthy and the REST, SOAP, and WebSocket checks
   against the containerized service.
7. Kubernetes Pods Ready, ServiceA availability through ServiceB, and the
   completed versioned image rollout with replacement Pods Ready.
8. GitHub Actions run showing successful restore, Release build, tests, and
   both Docker image build steps.

The final GitHub Actions run was verified through the read-only GitHub API and
passed all eight steps; its run details are in `github-actions-run.log`. A
screen capture remains a manual item only if the submission requires one.

Do not include JWTs, passwords, `.env` values, or secret contents in evidence.
