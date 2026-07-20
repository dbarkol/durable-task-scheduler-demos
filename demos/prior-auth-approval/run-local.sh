#!/usr/bin/env bash
# Run the whole demo on the host (no app containers): DTS emulator in Docker + worker + API + frontend.
# Requires: Docker, .NET 8 SDK, Node.js. Press Ctrl+C to stop everything.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CONNECTION_STRING="Endpoint=http://localhost:8080;TaskHub=default;Authentication=None"
API_PORT=5080
FRONTEND_PORT=5173

# Identifies this demo's own worker/API/frontend processes regardless of which checkout they were
# started from. A stale worker/API/frontend left running from another clone connects to the same
# emulator task hub and binds the same ports, which causes confusing, non-deterministic behavior
# (e.g. two workers competing for the same orchestrations) — so we detect and stop those too, not
# just processes under this directory.
DEMO_PROC_RE='PriorAuth\.(Worker|Api)|'"$(basename "$ROOT")"'/frontend/'

log() {
  echo "[run-local] $*"
}

is_demo_process() {
  local pid="$1"
  local cmd
  cmd="$(ps -p "$pid" -o command= 2>/dev/null || true)"
  [[ -n "$cmd" ]] && printf '%s\n' "$cmd" | grep -Eq "$DEMO_PROC_RE"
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
  local snapshot matches pid rest
  snapshot="$(ps -axo pid=,command=)"
  # Snapshot is captured before grep runs, so the matcher never matches itself.
  matches="$(printf '%s\n' "$snapshot" | grep -E "$DEMO_PROC_RE" || true)"
  [[ -z "$matches" ]] && return 0

  while read -r pid rest; do
    [[ -z "$pid" || "$pid" == "$$" ]] && continue
    if [[ "$rest" == *"$ROOT"* ]]; then
      log "Stopping stale demo process PID $pid"
    else
      log "Stopping demo process from another checkout (PID $pid): $rest"
    fi
    kill "$pid" 2>/dev/null || true
  done <<< "$matches"
}

# 1. DTS emulator (start or reuse the 'dtsemulator' container).
if docker ps --format '{{.Names}}' | grep -q '^dtsemulator$'; then
  echo "Emulator already running."
elif docker ps -a --format '{{.Names}}' | grep -q '^dtsemulator$'; then
  docker start dtsemulator >/dev/null
  echo "Started existing emulator container."
else
  docker run --name dtsemulator -d -p 8080:8080 -p 8082:8082 \
    mcr.microsoft.com/dts/dts-emulator:latest >/dev/null
  echo "Created emulator container."
fi
echo "Emulator: gRPC http://localhost:8080 | dashboard http://localhost:8082"

pids=()
cleanup() {
  echo
  echo "Stopping worker/API/frontend..."
  for p in "${pids[@]}"; do kill "$p" 2>/dev/null || true; done
}
trap cleanup EXIT INT TERM

export DURABLE_TASK_SCHEDULER_CONNECTION_STRING="$CONNECTION_STRING"

# Preflight: clear stale demo processes and guarantee deterministic ports.
cleanup_stale_demo_processes
free_port_or_fail "$API_PORT"
free_port_or_fail "$FRONTEND_PORT"

# 2. Worker.
( cd "$ROOT/dotnet" && dotnet run --project src/PriorAuth.Worker ) &
pids+=($!)

# 3. API (http://localhost:5080).
( cd "$ROOT/dotnet" && dotnet run --project src/PriorAuth.Api ) &
pids+=($!)

# 4. Frontend (http://localhost:5173).
( cd "$ROOT/frontend" && npm install && npm run dev -- --port "$FRONTEND_PORT" --strictPort ) &
pids+=($!)

echo
echo "Starting worker + API (http://localhost:5080) + frontend (http://localhost:5173)."
echo "Open http://localhost:5173 once the frontend reports 'ready'. Ctrl+C to stop."
wait
