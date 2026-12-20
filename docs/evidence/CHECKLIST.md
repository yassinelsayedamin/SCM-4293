# Submission evidence checklist

No screenshots or deployment logs are included because the container daemon
and Kubernetes configuration were not available during this verification.
Capture these screenshots manually after running those environments:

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
7. Kubernetes pods Ready, ServiceA availability through ServiceB, and a
   completed rollout restart with the replacement pod Ready.
8. GitHub Actions run showing successful restore, Release build, tests, and
   both Docker image build steps.

Do not include JWTs, passwords, `.env` values, or secret contents in evidence.
