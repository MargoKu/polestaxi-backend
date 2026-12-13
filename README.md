# PolesTaxi — фаза 3 (Handlers)

Копия фазы 2 + HTTP (gRPC JSON transcoding), gRPC, GraphQL (Order), Kafka producer/consumer, JWT.

## Транспорт

| Сервис | HTTP | gRPC | Прочее |
| --- | --- | --- | --- |
| Gateway | 8080 | — | YARP → сервисы; Bearer → Auth `ValidateToken` |
| User | 8081 | 9081 | Kafka `user.registered` |
| Auth | 8082 | 9082 | JWT + Redis jti |
| Driver | 8083 | 9083 | Kafka `driver.registered` |
| Order | 8084 | 9084 | GraphQL `/graphql` |
| Wallet | 8085 | 9085 | Kafka `payment.completed` |
| Analytic | 8086 | 9086 | Kafka consumer |

Downstream после Gateway читает `x-user-id` / `x-user-roles`. Без Gateway те же заголовки можно передать вручную.

Идентичность: `POST /v1/users/register`, `/v1/auth/login`, `/v1/auth/refresh` — без токена.

## Хранилища + Kafka

На Windows часто уже стоят PostgreSQL `:5432`, Redis `:6379`, MongoDB `:27017`. Compose **не** занимает эти порты: клиент иначе попадает в системный Postgres (`role "polestaxi" does not exist`), а контейнер даже не стартует.

| Сервис | Хост | В контейнере |
| --- | --- | --- |
| Postgres | 127.0.0.1:15432 | 5432 |
| Redis | 127.0.0.1:16379 | 6379 |
| MongoDB | 127.0.0.1:27018 | 27017 |
| ClickHouse HTTP | 127.0.0.1:8123 | 8123 |
| ClickHouse native | 127.0.0.1:19000 | 9000 |
| Elasticsearch | 127.0.0.1:9200 | 9200 |
| Kafka | 127.0.0.1:9092 | 9092 |

```bash
docker compose -f deploy/docker-compose.yml up -d --wait
```

Или всё сразу (compose + 7 сервисов):

```bash
bash deploy/run-all.sh
```

Строки подключения: [`.env.example`](.env.example). Если Kafka не запущена, `KAFKA_BROKERS` можно не задавать — регистрация не падает.

## Сборка и тесты

```bash
dotnet restore PolesTaxi.slnx
dotnet build PolesTaxi.slnx
dotnet test PolesTaxi.slnx
```

Тесты поднимают Testcontainers на своих портах и **не** требуют compose.

## Запуск (пример User)

```bash
export MONGO_CONNECTION=mongodb://127.0.0.1:27018
export HTTP_ADDR=http://0.0.0.0:8081
export GRPC_ADDR=http://0.0.0.0:9081
dotnet run --project services/user-service/PolesTaxi.UserService.csproj
curl -s http://127.0.0.1:8081/healthz
```

Seed: `SEED=true` → `admin@polestaxi.local` / `Admin123!`.

Auth login (нужен User gRPC): `USER_GRPC_ADDR=http://127.0.0.1:9081` (это значение по умолчанию).

## Следующий шаг

Скопировать `3-фаза` → `4-фаза` и реализовать бизнес-логику (саги, pricing, статус-машины).
