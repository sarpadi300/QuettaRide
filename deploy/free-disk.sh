#!/usr/bin/env bash
# Run on the VPS before a release is copied. The new API image is not loaded yet,
# so unused images can be removed. Never delete Docker volumes.
set +e
docker container prune -f >/dev/null 2>&1
docker image prune -af >/dev/null 2>&1
docker builder prune -af >/dev/null 2>&1
root="${QR_ROOT:-$HOME/quetta-ride}"
find "$root/releases" -type f \( -name api.tar -o -name api.tar.gz -o -name api.tar.gz.tmp \) -delete 2>/dev/null
if [[ -d "$root/backups" ]]; then
    find "$root/backups" -mindepth 1 -maxdepth 1 -type d | while read -r dir; do
        if [[ -f "$dir/private-data.tgz" ]] && ! gzip -t "$dir/private-data.tgz" 2>/dev/null; then
            rm -f "$dir/private-data.tgz"
        fi
    done
    find "$root/backups" -mindepth 1 -maxdepth 1 -type d -printf '%T@ %p\n' | sort -nr | awk 'NR>1 {print $2}' | while read -r dir; do
        rm -rf "$dir"
    done
fi
if docker image inspect postgis/postgis:17-3.5 >/dev/null 2>&1; then
    docker run --rm --user 0 --network none --entrypoint bash \
        -v /var/lib/docker/containers:/containers \
        postgis/postgis:17-3.5 \
        -c 'find /containers -type f -name "*-json.log" -size +20M -exec truncate -s 0 {} +' >/dev/null 2>&1
fi
sudo -n journalctl --vacuum-size=50M >/dev/null 2>&1
df -h /
