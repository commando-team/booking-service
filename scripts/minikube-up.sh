#!/usr/bin/env bash
set -euo pipefail

if ! minikube status >/dev/null 2>&1; then
  echo "Starting minikube..."
  minikube start --cpus=2 --memory=4096
fi

minikube addons enable ingress >/dev/null

if [ ! -f .env ]; then
  echo "Creating .env from .env.example..."
  cp .env.example .env
fi

set -a
source .env
set +a

echo "Building and loading Docker images into Minikube..."
docker build -t booking-service-api:latest -f BookingService/API/Dockerfile ./BookingService
docker build -t booking-service-worker:latest -f BookingService/Worker/Dockerfile ./BookingService
docker build -t booking-service-notification:latest -f BookingService/Notification/Dockerfile ./BookingService
# фронт ходит в API и хаб через тот же ingress, с которого открыт
docker build -t booking-service-frontend:latest \
  --build-arg VITE_API_URL=/ \
  --build-arg VITE_NOTIFICATION_URL=/notification \
  ./frontend

minikube image load booking-service-api:latest
minikube image load booking-service-worker:latest
minikube image load booking-service-notification:latest
minikube image load booking-service-frontend:latest

echo "Applying Kubernetes namespace and secrets..."
kubectl apply -f k8s/base/namespace.yaml
kubectl create secret generic booking-secrets \
  --namespace booking-service \
  --from-literal=Jwt__Key="${JWT_KEY}" \
  --from-literal=RabbitMQ__Username="${RABBITMQ_USER}" \
  --from-literal=RabbitMQ__Password="${RABBITMQ_PASSWORD}" \
  --from-literal=ConnectionStrings__Mongo="${MONGO_CONNECTION_STRING:-mongodb://mongo:27017}" \
  --dry-run=client -o yaml | kubectl apply -f -

kubectl create configmap grafana-dashboard \
  --namespace booking-service \
  --from-file=deployment/grafana/dashboards/booking-service.json \
  --dry-run=client -o yaml | kubectl apply -f -

echo "Deploying manifests with Kustomize..."
kubectl apply -k k8s/overlays/minikube

echo "Waiting for deployments..."
kubectl rollout status deployment/mongo -n booking-service --timeout=180s
kubectl rollout status deployment/rabbit -n booking-service --timeout=180s
kubectl rollout status deployment/api -n booking-service --timeout=180s
kubectl rollout status deployment/worker -n booking-service --timeout=180s
kubectl rollout status deployment/notification -n booking-service --timeout=180s
kubectl rollout status deployment/frontend -n booking-service --timeout=180s

echo "Done! Current pods:"
kubectl get pods -n booking-service