$ErrorActionPreference = "Stop"

$prevPref = $ErrorActionPreference
$ErrorActionPreference = "Continue"
minikube status | Out-Null
$minikubeRunning = ($LASTEXITCODE -eq 0)
$ErrorActionPreference = $prevPref

if (-not $minikubeRunning) {
    Write-Host "Starting minikube..."
    minikube start --cpus=2 --memory=4096
    if ($LASTEXITCODE -ne 0) { throw "minikube start failed" }
}

minikube addons enable ingress | Out-Null

if (-not (Test-Path ".env")) {
    Write-Host "Creating .env from .env.example..."
    Copy-Item ".env.example" ".env"
}

Get-Content ".env" | ForEach-Object {
    if ($_ -match "^\s*([^#][^=]+)=(.*)$") {
        [Environment]::SetEnvironmentVariable($matches[1].Trim(), $matches[2].Trim(), "Process")
    }
}

$images = @(
    @{ Name = "booking-service-api:latest"; Dockerfile = "BookingService/API/Dockerfile" },
    @{ Name = "booking-service-worker:latest"; Dockerfile = "BookingService/Worker/Dockerfile" },
    @{ Name = "booking-service-notification:latest"; Dockerfile = "BookingService/Notification/Dockerfile" },
    # фронт ходит в API и хаб через тот же ingress, с которого открыт
    @{ Name = "booking-service-frontend:latest"; Dockerfile = "frontend/Dockerfile"; Context = "./frontend";
       BuildArgs = @("--build-arg", "VITE_API_URL=/", "--build-arg", "VITE_NOTIFICATION_URL=/notification") }
)

foreach ($img in $images) {
    Write-Host "Building $($img.Name)..."
    $context = if ($img.Context) { $img.Context } else { "./BookingService" }
    $buildArgs = if ($img.BuildArgs) { $img.BuildArgs } else { @() }
    docker build -t $img.Name -f $img.Dockerfile @buildArgs $context
    if ($LASTEXITCODE -ne 0) { throw "docker build failed for $($img.Name)" }

    Write-Host "Loading $($img.Name) into Minikube..."
    minikube image load $img.Name
    if ($LASTEXITCODE -ne 0) { throw "minikube image load failed for $($img.Name)" }
}

Write-Host "Applying namespace and secrets..."
kubectl apply -f k8s/base/namespace.yaml
$mongoConn = if ($env:MONGO_CONNECTION_STRING) { $env:MONGO_CONNECTION_STRING } else { "mongodb://mongo:27017" }
kubectl create secret generic booking-secrets `
  --namespace booking-service `
  --from-literal="Jwt__Key=$env:JWT_KEY" `
  --from-literal="RabbitMQ__Username=$env:RABBITMQ_USER" `
  --from-literal="RabbitMQ__Password=$env:RABBITMQ_PASSWORD" `
  --from-literal="ConnectionStrings__Mongo=$mongoConn" `
  --dry-run=client -o yaml | kubectl apply -f -
if ($LASTEXITCODE -ne 0) { throw "Failed to create secret" }

kubectl create configmap grafana-dashboard `
  --namespace booking-service `
  --from-file=deployment/grafana/dashboards/booking-service.json `
  --dry-run=client -o yaml | kubectl apply -f -

Write-Host "Deploying manifests..."
kubectl apply -k k8s/overlays/minikube
if ($LASTEXITCODE -ne 0) { throw "kubectl apply failed" }

foreach ($dep in @("mongo", "rabbit", "api", "worker", "notification", "frontend")) {
    kubectl rollout status "deployment/$dep" -n booking-service --timeout=180s
    if ($LASTEXITCODE -ne 0) { throw "Rollout failed for $dep" }
}

kubectl get pods -n booking-service