#!/usr/bin/env bash
# Kopia zapasowa wszystkich danych strony: baza (spójna, także podczas pracy), pliki, motywy, klucze.
# Codziennie o 3:30:  echo '30 3 * * * root /usr/local/bin/deepweb-backup' | sudo tee /etc/cron.d/deepweb-backup
set -euo pipefail

data=/var/lib/deepweb
dest="${DEEPWEB_BACKUP_DIR:-/var/backups/deepweb}"
keep_days="${DEEPWEB_BACKUP_KEEP_DAYS:-14}"
stamp="$(date +%Y%m%d-%H%M%S)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

install -d -m 700 "$dest"
if command -v sqlite3 >/dev/null; then
    sqlite3 "$data/deepweb.db" ".backup '$tmp/deepweb.db'"
else
    echo "Brak sqlite3 (apt install sqlite3) — kopiuję plik bazy bezpośrednio." >&2
    cp "$data"/deepweb.db* "$tmp/"
fi

tar -czf "$dest/deepweb-$stamp.tar.gz" -C "$tmp" . -C "$data" storage keys
chmod 600 "$dest/deepweb-$stamp.tar.gz"
find "$dest" -name 'deepweb-*.tar.gz' -mtime +"$keep_days" -delete
echo "Kopia: $dest/deepweb-$stamp.tar.gz"
