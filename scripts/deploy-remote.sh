#!/usr/bin/env bash
# Запускается CD-пайплайном на VM (по SSH) из распакованного бандла:
#   bash deploy-remote.sh <папка бандла>
# В бандле: secrets.yaml, k8s/, dashboards/*.json
set -euo pipefail

dir="${1:?usage: deploy-remote.sh <bundle dir>}"
ns=booking-service
cd "$dir"

# kubectl из k3s без KUBECONFIG лезет в /etc/rancher/k3s/k3s.yaml (только для root)
export KUBECONFIG="${KUBECONFIG:-$HOME/.kube/config}"

kubectl apply -f k8s/base/namespace.yaml

echo "Applying secrets..."
kubectl apply -f secrets.yaml
rm -f secrets.yaml

echo "Applying Grafana dashboards..."
kubectl create configmap grafana-dashboard \
  --namespace "$ns" \
  --from-file=dashboards/ \
  --dry-run=client -o yaml | kubectl apply -f -

echo "Applying manifests..."
kubectl apply -k k8s/overlays/yandex

# Секреты и дашборды не меняют шаблон пода, поэтому зависящие от них сервисы
# перезапускаем явно, чтобы они подхватили новые значения
kubectl rollout restart deployment/grafana -n "$ns"

for dep in mongo rabbit api worker notification frontend prometheus grafana loki tempo alloy; do
  kubectl rollout status "deployment/$dep" -n "$ns" --timeout=300s
done

kubectl get pods -n "$ns" -o wide
