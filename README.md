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
- **Notification (AsyncAPI UI):** http://localhost:8081/asyncapi/ui/index.html
- **Notification (AsyncAPI JSON):** http://localhost:8081/asyncapi/asyncapi.json
- **Grafana:** http://localhost:3000
- **RabbitMQ Management UI:** http://localhost:15672 (по умолчанию `guest` / `guest`)
- **Prometheus:** http://localhost:9090
- **Grafana Alloy UI:** http://localhost:12345
- **Loki API:** http://localhost:3100
- **Tempo API:** http://localhost:3200