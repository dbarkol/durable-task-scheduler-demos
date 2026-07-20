#!/usr/bin/env bash
# Run the demo on the host against a PROVISIONED (Azure) Durable Task Scheduler — no emulator.
#
# Auth uses DefaultAzureCredential (your `az login`), so grant your user the
# "Durable Task Data Contributor" role on the scheduler / task hub first.
# Full runbook: docs/CONNECTING-TO-AZURE.md
#
# Usage — provide the scheduler one of three ways:
#   1. Resolve the endpoint from Azure by name:
#        ./run-remote.sh -g <resource-group> -s <scheduler-name> [-t <task-hub>]
#   2. Pre-set the endpoint:
#        DTS_ENDPOINT=https://<name>.<region>.durabletask.io TASKHUB_NAME=<hub> ./run-remote.sh
#   3. Pre-set a full connection string:
#        DURABLE_TASK_SCHEDULER_CONNECTION_STRING="Endpoint=...;Authentication=DefaultAzure" ./run-remote.sh
#
# Requires: .NET 8 SDK, Node.js, and (for mode 1) Azure CLI with the `durabletask` extension.
# Startup preflight:
#   - Stops stale prior-auth demo worker/API/frontend processes.
#   - Enforces fixed ports (API 5080, frontend 5173).
#   - Fails fast if non-demo processes own those ports.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
API_PORT=5080
FRONTEND_PORT=5173

log() {
  echo "[run-remote] $*"
}

is_demo_process() {
  local pid="$1"
  local cmd
  cmd="$(ps -p "$pid" -o command= 2>/dev/null || true)"
  [[ "$cmd" == *"$ROOT/dotnet/src/"* || "$cmd" == *"$ROOT/frontend"* ]]
}

free_port_or_fail() {
  local port="$1"
  local pids pid
  pids="$(lsof -nP -tiTCP:"$port" -sTCP:LISTEN 2>/dev/null || true)"
  if [[ -z "$pids" ]]; then
    return 0
  fi

  for pid in $pids; do
    if is_demo_process "$pid"; then
      log "Stopping stale demo process PID $pid on port $port"
      kill "$pid" 2>/dev/null || true
    else
      local owner
      owner="$(ps -p "$pid" -o command= 2>/dev/null || echo "unknown")"
      echo "ERROR: port $port is already in use by a non-demo process (PID $pid):" >&2
      echo "  $owner" >&2
      echo "Please stop that process and run this script again." >&2
      exit 1
    fi
  done

  local deadline=$((SECONDS + 5))
  while [[ $SECONDS -lt $deadline ]]; do
    if ! lsof -nP -iTCP:"$port" -sTCP:LISTEN >/dev/null 2>&1; then
      return 0
    fi
    sleep 0.2
  done

  echo "ERROR: port $port is still in use after cleanup." >&2
  exit 1
}

cleanup_stale_demo_processes() {
  local stale_pids
  stale_pids="$(ps -axo pid=,command= | awk -v root="$ROOT" '$0 ~ root"/dotnet/src/" || $0 ~ root"/frontend" { print $1 }')"
  if [[ -n "$stale_pids" ]]; then
    log "Stopping stale demo processes: $stale_pids"
    kill $stale_pids 2>/dev/null || true
  fi
}

# Load .env from the demo root if present, so `./run-remote.sh` with no args uses those settings.
if [[ -f "$ROOT/.env" ]]; then
  echo "Loading configuration from $ROOT/.env"
  set -a
  # shellcheck disable=SC1091
  source "$ROOT/.env"
  set +a
fi

RESOURCE_GROUP=""
SCHEDULER_NAME=""
TASK_HUB="${TASKHUB_NAME:-}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    -g|--resource-group) RESOURCE_GROUP="$2"; shift 2 ;;
    -s|--scheduler)      SCHEDULER_NAME="$2"; shift 2 ;;
    -t|--taskhub)        TASK_HUB="$2"; shift 2 ;;
    -h|--help)           sed -n '2,20p' "$0"; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

# Resolve the connection configuration -----------------------------------------------------
if [[ -n "${DURABLE_TASK_SCHEDULER_CONNECTION_STRING:-}" ]]; then
  echo "Using DURABLE_TASK_SCHEDULER_CONNECTION_STRING from the environment."
  export DURABLE_TASK_SCHEDULER_CONNECTION_STRING
else
  if [[ -z "${DTS_ENDPOINT:-}" ]]; then
    if [[ -n "$RESOURCE_GROUP" && -n "$SCHEDULER_NAME" ]]; then
      echo "Resolving scheduler endpoint via az (rg=$RESOURCE_GROUP, scheduler=$SCHEDULER_NAME)..."
      DTS_ENDPOINT="$(az durabletask scheduler show \
        --resource-group "$RESOURCE_GROUP" --name "$SCHEDULER_NAME" \
        --query 'properties.endpoint' --output tsv)"
    else
      echo "ERROR: provide -g/-s (to resolve from Azure), or set DTS_ENDPOINT, or set DURABLE_TASK_SCHEDULER_CONNECTION_STRING." >&2
      echo "Run './run-remote.sh --help' for usage." >&2
      exit 2
    fi
  fi
  export DTS_ENDPOINT
  export TASKHUB_NAME="${TASK_HUB:-default}"
  export DTS_AUTHENTICATION="${DTS_AUTHENTICATION:-}"
  echo "Scheduler endpoint: $DTS_ENDPOINT"
  echo "Task hub:           $TASKHUB_NAME"
  echo "Authentication:     ${DTS_AUTHENTICATION:-DefaultAzure (inferred for a non-local endpoint)} — via your az login"

  # Friendly check: DefaultAzure needs a signed-in identity.
  if ! az account show >/dev/null 2>&1; then
    echo "WARNING: 'az account show' failed — run 'az login' so DefaultAzureCredential can authenticate." >&2
  fi
fi

pids=()
cleanup() {
  echo
  echo "Stopping worker/API/frontend..."
  for p in "${pids[@]}"; do kill "$p" 2>/dev/null || true; done
}
trap cleanup EXIT INT TERM

# Preflight: clear stale demo processes and guarantee deterministic ports.
cleanup_stale_demo_processes
free_port_or_fail "$API_PORT"
free_port_or_fail "$FRONTEND_PORT"

# 1. Worker.
( cd "$ROOT/dotnet" && dotnet run --project src/PriorAuth.Worker ) &
pids+=($!)

# 2. API (http://localhost:5080).
( cd "$ROOT/dotnet" && dotnet run --project src/PriorAuth.Api ) &
pids+=($!)

# 3. Frontend (http://localhost:5173).
( cd "$ROOT/frontend" && npm install && npm run dev -- --port "$FRONTEND_PORT" --strictPort ) &
pids+=($!)

echo
echo "Starting worker + API (http://localhost:5080) + frontend (http://localhost:5173) against the remote scheduler."
echo "Open http://localhost:5173 once the frontend reports 'ready'. Ctrl+C to stop."
wait
