#!/usr/bin/env bash

# Runs the Integration-Host example end-to-end as a scriptable smoke test:
#   1. builds and starts the self-contained docker compose stack (web + rendering +
#      minimal + isolated + kernel + postgres). All config is hardcoded (see docker-compose.yml); the only value
#      taken from the environment is the optional CKEDITOR_LICENSE_KEY, which falls
#      back to the TestHost's dotnet user-secret CKEditor:LicenseKey. The image
#      builds the WebWayCMS libraries from source (project references) — no packing
#      step is required. The rendering service is a rendering-only host on
#      http://localhost:45854 sharing the same database (WEBWAYCMS_DEPLOYMENT_MODE=
#      rendering, see WebWayCMS.TestHost/Program.cs); it starts after the admin host
#      is healthy, so the two never run migrations concurrently. The minimal service
#      renders the same site from the same database on http://localhost:45856, built on only
#      the packages its pages need (WebWayCMS.TestHost/MinimalHost). The isolated service
#      serves the Business tenant alone, from that tenant's own database, on
#      http://localhost:45857. The kernel service is a
#      host on WebWayCMS.Kernel alone, with its own database, on http://localhost:45855.
#   2. polls http://localhost:45847, :45854, :45856, :45857 and :45855 until all five answer 200,
#      then exits 0
#
# By default every run starts from a clean database: any existing stack is torn down
# together with its postgres data volume first. Pass -p/--persist to keep the volume
# (a running stack is then updated in place and the existing data reused).
#
# Pass -u/--update for a faster restart of an already running stack: it keeps the
# database (implies -p), leaves postgres and smtp4dev untouched, rebuilds the image and
# redeploys only the web (admin), rendering, minimal and isolated containers, in that order (the
# others are recreated after the admin host is healthy, so migrations still never run
# concurrently). It fails if postgres is not running; start the stack normally first.
#
# On failure (startup error or timeout) the script dumps the compose logs, tears
# the stack down (dropping volumes unless -p), and exits non-zero. On success the
# stack is left running so you can browse to http://localhost:45847 and log in with
# the printed credentials.
#
# Usage:
#   ./scripts/StartIntegrationHost.sh        # tear down any existing stack + DB volume, start fresh
#   ./scripts/StartIntegrationHost.sh -p     # (--persist) keep the existing DB volume
#   ./scripts/StartIntegrationHost.sh -u     # (--update) rebuild + redeploy only web/rendering/minimal/isolated
set -euo pipefail
cd "$(dirname "$0")/.."

usage() {
    echo "Usage: $0 [-p|--persist] [-u|--update]"
    echo "  -p, --persist   keep the existing postgres data volume (default: start from a clean database)"
    echo "  -u, --update    rebuild and redeploy only the web, rendering, minimal + isolated containers of a running stack"
    echo "                  (keeps the database, postgres and smtp4dev; implies --persist)"
}

PERSIST=false
UPDATE=false
for arg in "$@"; do
    case "$arg" in
        -p|--persist) PERSIST=true ;;
        -u|--update) UPDATE=true; PERSIST=true ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $arg" >&2; usage >&2; exit 2 ;;
    esac
done

REPO_ROOT="$(pwd)"
HOST_DIR="$REPO_ROOT/WebWayCMS.TestHost"
TEST_URL="http://localhost:45847"
RENDERING_URL="http://localhost:45854"
MINIMAL_URL="http://localhost:45856"
ISOLATED_URL="http://localhost:45857"
KERNEL_URL="http://localhost:45855"
TIMEOUT_SECONDS=300
POLL_INTERVAL=5

# --- Step 0: start from a clean database ---------------------------------------
# Unless persisting, tear down any existing stack (running or stopped) and drop its
# postgres data volume, so this run seeds a fresh database. A no-op when nothing exists.
if [[ "$PERSIST" == false ]]; then
    echo "==> Tearing down any existing stack and its volumes ..."
    "$REPO_ROOT/scripts/TearDownIntegrationhost.sh"
fi


# --- Step 1: bring up the compose stack ---------------------------------------
# All config is hardcoded in docker-compose.yml (these are the matching values, used
# only for the success summary below). The CKEditor license key is the one value taken
# from the environment: CKEDITOR_LICENSE_KEY wins, else the TestHost's user-secret
# CKEditor:LicenseKey (`dotnet user-secrets set "CKEditor:LicenseKey" "<key>" --project
# WebWayCMS.TestHost/Integration-Host.csproj`). The compose stack runs as Production, so the
# app never reads user secrets itself. Exported (empty when neither is set) so compose
# substitution stays quiet.
if [[ -z "${CKEDITOR_LICENSE_KEY:-}" ]] && command -v dotnet >/dev/null 2>&1; then
    CKEDITOR_LICENSE_KEY="$(dotnet user-secrets list --project "$HOST_DIR/Integration-Host.csproj" 2>/dev/null \
        | sed -n 's/^CKEditor:LicenseKey = //p' || true)"
fi
export CKEDITOR_LICENSE_KEY="${CKEDITOR_LICENSE_KEY:-}"
if [[ -z "$CKEDITOR_LICENSE_KEY" ]]; then
    echo "==> No CKEditor license key (CKEDITOR_LICENSE_KEY or user-secret CKEditor:LicenseKey); rich text stays a plain textarea."
else
    echo "==> CKEditor license key found."
fi

cd "$HOST_DIR"

# Dump logs and tear the stack down; used on every failure path.
teardown_on_failure() {
    echo "==> Startup failed - dumping compose logs ..." >&2
    docker compose logs || true
    echo "==> Tearing down the compose stack ..." >&2
    if [[ "$PERSIST" == true ]]; then
        docker compose down || true
    else
        docker compose down --volumes || true
    fi
}

if [[ "$UPDATE" == true ]]; then
    # Only the app containers are redeployed, so the database must already be up.
    if ! docker compose ps --status running --services | grep -qx db; then
        echo "ERROR: --update needs a running stack (postgres is not running)." >&2
        echo "       Start it with ./scripts/StartIntegrationHost.sh (add -p to keep the existing DB volume)." >&2
        exit 1
    fi
    echo "==> Rebuilding the web, rendering, minimal + isolated images ..."
    if ! docker compose build web rendering minimal isolated; then
        # Nothing was redeployed yet: the running stack is untouched.
        echo "ERROR: image build failed; the running stack was left as it was." >&2
        exit 1
    fi
fi

# --- Step 2: poll the test URLs -----------------------------------------------
# Wait for a URL to answer 200. An error status is a startup failure; no response means
# the host is not up yet (or, for the hosts that share its databases, not started - they wait for the
# admin host's healthcheck).
wait_for() {
    local url="$1"
    local code
    echo "==> Polling $url (up to ${TIMEOUT_SECONDS}s) ..."
    local deadline=$(( SECONDS + TIMEOUT_SECONDS ))
    while (( SECONDS < deadline )); do
        code="$(curl -s -L -o /dev/null -w '%{http_code}' "$url" || true)"
        case "$code" in
            200)
                return 0
                ;;
            000)
                echo "  ... not ready yet (no response), retrying in ${POLL_INTERVAL}s"
                ;;
            *)
                echo "ERROR: $url returned HTTP $code" >&2
                teardown_on_failure
                exit 1
                ;;
        esac
        sleep "$POLL_INTERVAL"
    done
    echo "ERROR: timed out after ${TIMEOUT_SECONDS}s waiting for $url to return 200" >&2
    teardown_on_failure
    exit 1
}

# It knows no other host name than its tenant's, so its readiness endpoint is asked instead of a page.
wait_for_isolated() { wait_for "$ISOLATED_URL/healthz/ready"; }

if [[ "$UPDATE" == true ]]; then
    # Admin host first (it runs migrations + seeding); --no-deps leaves db/smtp4dev alone and
    # keeps compose from touching the other containers yet.
    echo "==> Redeploying the web (admin) container ..."
    if ! docker compose up -d --no-deps web; then
        teardown_on_failure
        exit 1
    fi
    wait_for "$TEST_URL"
    echo "==> Redeploying the rendering container ..."
    if ! docker compose up -d --no-deps rendering; then
        teardown_on_failure
        exit 1
    fi
    wait_for "$RENDERING_URL"
    echo "==> Redeploying the minimal container ..."
    if ! docker compose up -d --no-deps minimal; then
        teardown_on_failure
        exit 1
    fi
    wait_for "$MINIMAL_URL"
    echo "==> Redeploying the isolated container ..."
    if ! docker compose up -d --no-deps isolated; then
        teardown_on_failure
        exit 1
    fi
    wait_for_isolated
else
    echo "==> Building and starting the compose stack ..."
    if ! docker compose up --build -d; then
        teardown_on_failure
        exit 1
    fi
    wait_for "$TEST_URL"
    wait_for "$RENDERING_URL"
    wait_for "$MINIMAL_URL"
    wait_for_isolated
    wait_for "$KERNEL_URL"
fi

echo ""
echo "Integration host is up at $TEST_URL (admin), $RENDERING_URL (rendering-only), $MINIMAL_URL (minimal packages), http://corporate.localhost:45857 (one isolated tenant) and $KERNEL_URL (kernel only)"
echo ""
echo "Stack left running. Stop it with:"
echo "  ./scripts/TearDownIntegrationhost.sh      (add -p to keep the DB volume)"
exit 0
