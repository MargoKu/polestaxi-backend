#!/usr/bin/env bash
# Поднять Docker-хранилища и все 7 сервисов PolesTaxi (фаза 4).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

LOG_DIR="$ROOT/deploy/logs"
mkdir -p "$LOG_DIR"

echo "==> docker compose up"
docker compose -f deploy/docker-compose.yml up -d --wait

export ASPNETCORE_URLS=""
export SEED=true
export MONGO_CONNECTION=mongodb://127.0.0.1:27018
export MONGO_USER_DATABASE=polestaxi_users
export MONGO_DRIVER_DATABASE=polestaxi_drivers
export REDIS_CONNECTION=127.0.0.1:16379
export POSTGRES_CONNECTION='Host=127.0.0.1;Port=15432;Database=polestaxi_wallet;Username=polestaxi;Password=polestaxi'
export ELASTICSEARCH_URI=http://127.0.0.1:9200
export CLICKHOUSE_CONNECTION='Host=127.0.0.1;Port=8123;Database=default'
export KAFKA_BROKERS=127.0.0.1:9092
export WALLET_INITIAL_BALANCE=5000
export DRIVER_GRPC_ADDR=http://127.0.0.1:9083
export WALLET_GRPC_ADDR=http://127.0.0.1:9085
export USER_GRPC_ADDR=http://127.0.0.1:9081
export AUTH_GRPC_ADDR=http://127.0.0.1:9082

echo "==> dotnet build"
dotnet build PolesTaxi.slnx -v q

start_svc() {
  local name="$1"
  local http="$2"
  local grpc="$3"
  local project="$4"
  echo "==> start $name ($http)"
  HTTP_ADDR="$http" GRPC_ADDR="$grpc" \
    nohup dotnet run --project "$project" --no-build \
    >"$LOG_DIR/$name.log" 2>&1 &
  echo $! >"$LOG_DIR/$name.pid"
}

start_svc user     http://0.0.0.0:8081 http://0.0.0.0:9081 services/user-service/PolesTaxi.UserService.csproj
start_svc auth     http://0.0.0.0:8082 http://0.0.0.0:9082 services/auth-service/PolesTaxi.AuthService.csproj
start_svc driver   http://0.0.0.0:8083 http://0.0.0.0:9083 services/driver-service/PolesTaxi.DriverService.csproj
start_svc order    http://0.0.0.0:8084 http://0.0.0.0:9084 services/order-service/PolesTaxi.OrderService.csproj
start_svc wallet   http://0.0.0.0:8085 http://0.0.0.0:9085 services/wallet-service/PolesTaxi.WalletService.csproj
start_svc analytic http://0.0.0.0:8086 http://0.0.0.0:9086 services/analytic-service/PolesTaxi.AnalyticService.csproj
start_svc gateway  http://0.0.0.0:8080 http://0.0.0.0:8080 services/gateway-service/PolesTaxi.GatewayService.csproj

echo "==> waiting for healthz"
for port in 8081 8082 8083 8084 8085 8086 8080; do
  ok=0
  for _ in $(seq 1 60); do
    if curl -sf "http://127.0.0.1:${port}/healthz" >/dev/null 2>&1 \
       || curl -sf "http://127.0.0.1:${port}/" >/dev/null 2>&1; then
      ok=1
      break
    fi
    sleep 1
  done
  if [[ "$ok" -ne 1 ]]; then
    echo "port $port did not become ready; last logs:" >&2
    tail -n 40 "$LOG_DIR"/*.log >&2 || true
    exit 1
  fi
  echo "    :$port ok"
done

echo "PolesTaxi is up. Gateway: http://127.0.0.1:8080"
echo "Logs: $LOG_DIR"
