@echo off
setlocal

if "%JWT_SECRET%"=="" (
    echo JWT_SECRET must be set in this CMD window before deployment.
    exit /b 1
)
if "%AUTH_ADMIN_USERNAME%"=="" (
    echo AUTH_ADMIN_USERNAME must be set in this CMD window.
    exit /b 1
)
if "%AUTH_ADMIN_PASSWORD%"=="" (
    echo AUTH_ADMIN_PASSWORD must be set in this CMD window.
    exit /b 1
)
if "%AUTH_USER_USERNAME%"=="" (
    echo AUTH_USER_USERNAME must be set in this CMD window.
    exit /b 1
)
if "%AUTH_USER_PASSWORD%"=="" (
    echo AUTH_USER_PASSWORD must be set in this CMD window.
    exit /b 1
)

kubectl apply -f k8s\namespace.yaml
if errorlevel 1 exit /b 1

kubectl create secret generic jwt-secret --namespace scm-4293 --from-literal=JWT_SECRET=%JWT_SECRET% --from-literal=AUTH_ADMIN_USERNAME=%AUTH_ADMIN_USERNAME% --from-literal=AUTH_ADMIN_PASSWORD=%AUTH_ADMIN_PASSWORD% --from-literal=AUTH_USER_USERNAME=%AUTH_USER_USERNAME% --from-literal=AUTH_USER_PASSWORD=%AUTH_USER_PASSWORD% --dry-run=client -o yaml | kubectl apply -f -
if errorlevel 1 exit /b 1

kubectl apply -f k8s\serviceb-deployment.yaml
if errorlevel 1 exit /b 1
kubectl apply -f k8s\serviceb-service.yaml
if errorlevel 1 exit /b 1
kubectl apply -f k8s\servicea-deployment.yaml
if errorlevel 1 exit /b 1
kubectl apply -f k8s\servicea-service.yaml
if errorlevel 1 exit /b 1

kubectl rollout status deployment/serviceb --namespace scm-4293 --timeout=180s
if errorlevel 1 exit /b 1
kubectl rollout status deployment/servicea --namespace scm-4293 --timeout=180s
if errorlevel 1 exit /b 1
kubectl get pods,services --namespace scm-4293
exit /b %errorlevel%
