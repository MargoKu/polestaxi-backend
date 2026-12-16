# PolesTaxi — фаза 4 (Business Logic)

Копия фазы 3 + сага поездки: Order оркестрирует Driver и Wallet, pricing, RBAC на Gateway, unit-тесты service-слоя.

## Что добавлено относительно фазы 3

- Заказ: списание при create, назначение водителя, accept/decline/start/complete, refund при cancel
- Кошелёк: идемпотентный Debit/Refund, 409 при нехватке средств
- Регистрация падает, если Wallet/Driver недоступны
- Gateway режет по ролям (`docs/RBAC.md`)

Жизненный цикл заказа: `created` → `driver_assigned` → `in_progress` → `completed` | `cancelled`.

Водительские действия (JWT Driver):

- `POST /v1/orders/{id}/accept`
- `POST /v1/orders/{id}/decline`
- `POST /v1/orders/{id}/start`
- `POST /v1/orders/{id}/complete`

## Инфра и порты

Как в фазе 3: системный Postgres/Redis/Mongo на `:5432`/`:6379`/`:27017` не трогаем.

```bash
docker compose -f deploy/docker-compose.yml up -d --wait
# или всё сразу:
bash deploy/run-all.sh
```

Строки подключения: [`.env.example`](.env.example).

## Сборка и тесты

```bash
dotnet restore PolesTaxi.slnx
dotnet build PolesTaxi.slnx
dotnet test PolesTaxi.slnx
```

## Следующий шаг

Скопировать `4-фаза` → `5-фаза` (интеграция, k8s — InnoTaxi Phase 7).
