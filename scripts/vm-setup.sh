#!/usr/bin/env bash
# Разовая подготовка VM в Яндекс Облаке (Ubuntu 24.04) под CD-деплой.
# Запуск на VM от пользователя деплоя:
#   curl -fsSL https://raw.githubusercontent.com/commando-team/booking-service/main/scripts/vm-setup.sh | sudo bash
# или скопировать файл на VM и выполнить: sudo bash vm-setup.sh
#
# Что делает:
#   1. ставит k3s (одноузловой Kubernetes) без встроенного Traefik;
#   2. ставит ingress-nginx; встроенный в k3s ServiceLB открывает его на портах 80/443 VM;
#   3. даёт пользователю деплоя kubectl без sudo.
# Скрипт идемпотентный: повторный запуск ничего не ломает.
set -euo pipefail

INGRESS_NGINX_VERSION="${INGRESS_NGINX_VERSION:-controller-v1.15.1}"
DEPLOY_USER="${DEPLOY_USER:-${SUDO_USER:-}}"

if [ "$(id -u)" -ne 0 ]; then
  echo "Run as root: sudo bash $0" >&2
  exit 1
fi
if [ -z "$DEPLOY_USER" ] || [ "$DEPLOY_USER" = root ]; then
  echo "Cannot detect deploy user. Run via sudo from that user or set DEPLOY_USER=<name>." >&2
  exit 1
fi

echo "==> Installing base packages"
apt-get update -y
apt-get install -y curl ca-certificates

echo "==> Installing k3s"
if ! command -v k3s >/dev/null 2>&1; then
  curl -sfL https://get.k3s.io | INSTALL_K3S_EXEC="server --disable traefik --write-kubeconfig-mode 600" sh -
fi
systemctl enable --now k3s

echo "==> Waiting for the node to become Ready"
until grep -q " Ready" <<<"$(k3s kubectl get nodes 2>/dev/null)"; do sleep 3; done

echo "==> kubectl for $DEPLOY_USER"
user_home="$(getent passwd "$DEPLOY_USER" | cut -d: -f6)"
install -d -m 700 -o "$DEPLOY_USER" -g "$DEPLOY_USER" "$user_home/.kube"
install -m 600 -o "$DEPLOY_USER" -g "$DEPLOY_USER" /etc/rancher/k3s/k3s.yaml "$user_home/.kube/config"

echo "==> Installing ingress-nginx ($INGRESS_NGINX_VERSION)"
k3s kubectl apply -f "https://raw.githubusercontent.com/kubernetes/ingress-nginx/${INGRESS_NGINX_VERSION}/deploy/static/provider/cloud/deploy.yaml"
k3s kubectl -n ingress-nginx rollout status deployment/ingress-nginx-controller --timeout=300s
# Job'ы admission-webhook после завершения удаляются сами, поэтому ждём только оставшиеся
if [ -n "$(k3s kubectl -n ingress-nginx get jobs -o name 2>/dev/null)" ]; then
  k3s kubectl -n ingress-nginx wait --for=condition=complete job --all --timeout=180s || true
fi

echo
echo "Done. Check from your machine: curl -i http://<VM IP>/  (до первого деплоя ingress отвечает 404)"
k3s kubectl get nodes -o wide
k3s kubectl -n ingress-nginx get svc ingress-nginx-controller
