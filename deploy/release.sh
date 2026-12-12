#!/usr/bin/env bash
set -euo pipefail
umask 077
release=$(cd "$(dirname "$0")" && pwd)
revision=$(basename "$release")
[[ $revision =~ ^[0-9a-f]{40}$ ]] || { echo "Expected a Git commit as the release directory."; exit 1; }
root=$(cd "$release/../.." && pwd)
export QR_ROOT="$root"
exec 9>"$root/deploy.lock"
flock -w 180 9
if [[ ! -f "$root/.env" ]]; then
    if docker volume inspect quettaride_postgres >/dev/null 2>&1; then
        echo "Restore the existing database credentials before deploying."; exit 1
    fi
    {
        echo "DB_ADMIN_PASSWORD=$(openssl rand -hex 32)"
        echo "DB_APP_PASSWORD=$(openssl rand -hex 32)"
    } > "$root/.env.new"
    mv "$root/.env.new" "$root/.env"
fi
touch "$root/api.env"
image="quetta-ride-api:$revision"
docker image inspect "$image" >/dev/null
printf 'API_IMAGE=%s\n' "$image" > "$release/release.env"
pilot_enabled=false
pilot_env=()
if [[ -s "$root/pilot.env" ]]; then
    end=$(sed -n 's/^TESTING_ENDS_AT=//p' "$root/pilot.env")
    if [[ $(date -ud "$end" +%s) -gt $(date -u +%s) ]]; then
        pilot_env=(--env-file "$root/pilot.env")
        pilot_enabled=true
    fi
elif [[ ${TESTING_ENABLED:-false} == true ]]; then
    # CI supplies temporary, role-specific invites for the disposable verification stack.
    pilot_enabled=true
fi
compose=(docker compose --env-file "$root/.env" --env-file "$release/release.env" "${pilot_env[@]}" -f "$release/compose.yml")
db_image=postgis/postgis:17-3.5
pulled=0
for attempt in 1 2 3 4 5; do
    if docker pull "$db_image"; then
        pulled=1
        break
    fi
    echo "Database image pull failed on attempt $attempt"
    sleep $((attempt * 8))
done
[[ $pulled -eq 1 ]] || { echo "Could not pull $db_image"; exit 1; }
if ! "${compose[@]}" up -d --pull missing --wait --wait-timeout 120 db \
    && ! "${compose[@]}" up -d --pull never --wait --wait-timeout 120 db; then
    echo "Starting the database with the installed compose defaults"
    "${compose[@]}" up -d --wait --wait-timeout 120 db
fi
gateway=$(docker network inspect quettaride_default --format '{{(index .IPAM.Config 0).Gateway}}')
printf 'PROXY_ADDRESS=%s\n' "$gateway" >> "$release/release.env"

if [[ -L "$root/current" ]]; then
    mkdir -p "$root/backups"
    snapshot=$(mktemp -d "$root/backups/$(date -u +%Y%m%dT%H%M%SZ)-XXXX")
    "${compose[@]}" exec -T db pg_dump -U postgres -d QRDB -Fc > "$snapshot/QRDB.dump"
    "${compose[@]}" exec -T db pg_restore --list < "$snapshot/QRDB.dump" > /dev/null
    "${compose[@]}" run --rm -T --no-deps --entrypoint tar api -C /var/lib/quetta-ride -czf - . > "$snapshot/private-data.tgz"
    gzip -t "$snapshot/private-data.tgz"
fi

# The health check can pass before Postgres accepts a database connection.
# psql then exits 2, which is what was failing the release check.
ready=0
for _ in $(seq 1 40); do
    if "${compose[@]}" exec -T db pg_isready -U postgres -d QRDB; then
        ready=1
        break
    fi
    sleep 3
done
[[ $ready -eq 1 ]] || { echo "Postgres did not accept connections."; exit 1; }

# Give the runtime role access to QRDB's schema. Only the database owner installs PostGIS.
set -a
source "$root/.env"
set +a
"${compose[@]}" exec -T -e DB_APP_PASSWORD db psql -X -v ON_ERROR_STOP=1 -U postgres -d QRDB <<'SQL'
\getenv app_password DB_APP_PASSWORD
CREATE EXTENSION IF NOT EXISTS postgis;
SELECT format('CREATE ROLE qr_app LOGIN PASSWORD %L', :'app_password')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'qr_app') \gexec
GRANT CONNECT ON DATABASE "QRDB" TO qr_app;
GRANT USAGE, CREATE ON SCHEMA public TO qr_app;
SQL
unset DB_ADMIN_PASSWORD DB_APP_PASSWORD
"${compose[@]}" run --rm -T --no-deps api --prepare
if [[ $pilot_enabled == true ]]; then
    "${compose[@]}" up -d --no-deps testing
fi
"${compose[@]}" up -d --no-deps api
base=http://127.0.0.1:5291
request=(curl -fsS --max-time 12 -H 'Host: ride.sarpadi.com' -H 'X-Forwarded-Proto: https')
"${request[@]}" --retry 20 --retry-delay 2 --retry-all-errors "$base/health/ready" >/dev/null
"${request[@]}" "$base/api/info" | python3 -c 'import json,sys; assert json.load(sys.stdin)["development"] is False'
"${request[@]}" "$base/admin/login" | grep -qi 'password'
if [[ $pilot_enabled == true ]]; then
    "${request[@]}" --retry 15 --retry-delay 2 --retry-all-errors "$base/testing/api/info" | python3 -c 'import json,sys; assert json.load(sys.stdin)["development"] is True'
fi
ln -sfn "$release" "$root/current.new"
mv -Tf "$root/current.new" "$root/current"
echo "API and admin login passed local production checks for $revision."
