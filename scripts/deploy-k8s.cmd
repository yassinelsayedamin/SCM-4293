@echo off
setlocal

if "%JWT_SECRET%"=="" (
    echo JWT_SECRET must be set in this CMD window before deployment.
    exit /b 1
)

kubectl apply -f k8s\namespace.yaml
if errorlevel 1 exit /b 1

kubectl create secret generic jwt-secret --namespace scm-4293 --from-literal=JWT_SECRET=%JWT_SECRET% --dry-run=client -o yaml | kubectl apply -f -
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
