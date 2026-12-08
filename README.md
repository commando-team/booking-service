# BookingService

Сервис бронирования ресурсов (переговорных комнат, оборудования и т.п.) на базе .NET 10, MongoDB, RabbitMQ (MassTransit) и SignalR.

## Архитектура

- **API** (`BookingService/API`) — REST API с JWT-авторизацией, CRUD ресурсов и бронирований, подтверждение присутствия (check-in) и публикация событий в RabbitMQ.
- **Worker** (`BookingService/Worker`) — фоновый сервис с lease-блокировкой в MongoDB. Периодически проверяет неподтверждённые просроченные бронирования, переводит их в статус `AutoCancelled`, освобождает слот и публикует события в RabbitMQ.
- **Notification** (`BookingService/Notification`) — SignalR-хаб, подписанный на события бронирований из RabbitMQ, для отправки персональных уведомлений и broadcast-сообщений об освобождении слотов.
- **Shared** (`BookingService/Shared`) — общие контракты событий, перечисления и middleware/фильтры для проброса `X-Correlation-ID`.
- **Frontend** (`frontend`) — React + Vite SPA (SlotFlow), в Docker собирается в статику и отдаётся через nginx. Адреса API и SignalR-хаба задаются при сборке через `FRONTEND_API_URL` / `FRONTEND_NOTIFICATION_URL` в `.env` (по умолчанию localhost) и могут быть изменены в настройках подключения прямо в UI.
- **Мониторинг и логирование** — Prometheus (метрики), Alloy + Loki (логи), Alloy + Tempo (трассировка), Grafana (дашборды и Explore).

## Требования

- Docker и Docker Compose
- Для локальной сборки и тестов: .NET 10 SDK

## Запуск через Docker Compose

1. Создайте файл `.env` в корне репозитория (или скопируйте из `.env.example`):

2. Соберите и запустите контейнеры:

```bash
docker compose up -d --build
```

3. Остановка:

```bash
docker compose down
```

## Запуск тестов

```bash
dotnet test BookingService/BookingService.sln
```

frontend dev

```bash
cd frontend
npm install
npm run dev -- --port 5174
```

## Доступные сервисы и ссылки (после запуска)

- **Frontend (SlotFlow):** http://localhost:5173
- **API (Swagger UI):** http://localhost:8080/swagger
- **Notification (SignalR Hub):** http://localhost:8081/notification
- **Grafana:** http://localhost:3000
- **RabbitMQ Management UI:** http://localhost:15672 (по умолчанию `guest` / `guest`)
- **Prometheus:** http://localhost:9090
- **Grafana Alloy UI:** http://localhost:12345
- **Loki API:** http://localhost:3100
- **Tempo API:** http://localhost:3200

## CI/CD

| Workflow | Когда запускается | Что делает |
|---|---|---|
| `QA`  | каждый push и pull request | restore, `dotnet format --verify-no-changes`, build, тесты с покрытием; фронт: `npm ci`, проверка типов, сборка |
| `CD`  | push в `main`, ручной запуск | QA → сборка 4 Docker-образов → push в GHCR → деплой в k3s на VM |


## Деплой в Яндекс Облако

На одной VM в Яндекс Облаке работает k3s

| Путь | Сервис | Доступ |
|---|---|---|
| `/` | Frontend | открыт |
| `/api`, `/swagger` | API | JWT для API |
| `/notification` | SignalR-хаб | JWT |
| `/grafana` | Grafana | логин `admin`, пароль из `GRAFANA_ADMIN_PASSWORD` |
| `/rabbitmq` | RabbitMQ Management | логин `booking`, пароль из `RABBITMQ_PASSWORD` |
| `/prometheus` | Prometheus | basic auth: `admin`, пароль из `PROMETHEUS_BASIC_AUTH_PASSWORD` |


Текущий стенд: http://84.201.180.88

ss-nginx в 2026 году выведен сообществом Kubernetes из поддержки, но продолжает работать; та же версия контроллера используется в minikube.