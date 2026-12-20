# Repository credential and visibility review

## Visibility

The GitHub repository was checked through the read-only GitHub repository API.
It reported `private=false` and `visibility=public`. No repository visibility
or public access setting was changed.

## Credentials

- JWT signing uses the required `JWT_SECRET` runtime variable, with a minimum
  length check. No signing key is stored in application settings.
- Demo accounts are loaded only from `ServiceA/appsettings.Development.json`.
  Production requires `AUTH_ADMIN_USERNAME`, `AUTH_ADMIN_PASSWORD`,
  `AUTH_USER_USERNAME`, and `AUTH_USER_PASSWORD` from runtime configuration.
- The browser login form no longer contains a preset password.
- Kubernetes reads the signing key and auth credentials from the runtime
  `jwt-secret` Secret. The deployment script accepts those values from the
  current CMD environment and does not write them to repository files.
- Demo account literals are used in Development configuration, documentation,
  and integration tests. They are not production credentials.

## Repository and history scan

The tracked tree and Git history were scanned for JWT-shaped values, private
key markers, cloud access key patterns, the known local JWT key string, and
credential content in evidence logs. No real key or token was found. The
historical commits contain the assignment's demo login pair in earlier source
and documentation; no history rewrite was performed because those are public
demo values rather than production secrets.

## Runtime verification limit

The credential changes passed the Release build and all 27 tests. A Production
mode smoke check returned HTTP 401 for the Development demo login and HTTP 200
for runtime-configured credentials; no key, password, or token was written to
the evidence log.

The Docker Desktop engine stopped during the `1.0.1` image build (BuildKit
returned an EOF, then the engine pipe disappeared). The Docker Desktop CLI
later reported that the engine could not start, and the Kubernetes API became
unavailable. The Compose and Kubernetes success logs in this folder are from
the prior `1.0.0` deployment; this review does not claim those deployments use
the credential changes in this commit.
