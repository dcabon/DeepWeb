#!/usr/bin/env bash
# Instalacja i aktualizacja na serwerze. Uruchom z rozpakowanej paczki: sudo ./install.sh
# Kolejne uruchomienie = aktualizacja kodu; baza, pliki i klucze w /var/lib/deepweb zostają nietknięte.
set -euo pipefail

[[ $EUID -eq 0 ]] || { echo "Uruchom jako root: sudo ./install.sh"; exit 1; }
here="$(cd "$(dirname "$0")" && pwd)"
[[ -x "$here/app/DeepWeb.Web" ]] || { echo "Brak $here/app/DeepWeb.Web — uruchom z rozpakowanej paczki."; exit 1; }

id deepweb &>/dev/null || useradd --system --home-dir /var/lib/deepweb --shell /usr/sbin/nologin deepweb

install -d -o deepweb -g deepweb -m 750 /var/lib/deepweb /var/lib/deepweb/storage /var/lib/deepweb/keys
install -d -m 755 /etc/deepweb

if [[ ! -f /etc/deepweb/deepweb.env ]]; then
    install -m 600 "$here/deepweb.env.example" /etc/deepweb/deepweb.env
    echo ">>> Utworzono /etc/deepweb/deepweb.env — ustaw w nim hasło admina i domenę, potem uruchom ponownie ten skrypt."
    exit 0
fi

if [[ -f /var/lib/deepweb/deepweb.db ]]; then
    "$here/backup.sh" || echo "Uwaga: kopia zapasowa przed aktualizacją nie powiodła się."
fi

systemctl stop deepweb 2>/dev/null || true
rm -rf /opt/deepweb.new
cp -a "$here/app" /opt/deepweb.new
chown -R root:root /opt/deepweb.new
chmod 755 /opt/deepweb.new/DeepWeb.Web
rm -rf /opt/deepweb.old
[[ -d /opt/deepweb ]] && mv /opt/deepweb /opt/deepweb.old
mv /opt/deepweb.new /opt/deepweb

install -m 644 "$here/deepweb.service" /etc/systemd/system/deepweb.service
install -m 755 "$here/backup.sh" /usr/local/bin/deepweb-backup
systemctl daemon-reload
systemctl enable --now deepweb

# AllowedHosts odrzuca nieznane domeny, więc sprawdzamy pod pierwszą skonfigurowaną.
host="$(sed -n 's/^AllowedHosts=//p' /etc/deepweb/deepweb.env | cut -d';' -f1 | tr -d '[:space:]')"
[[ -z "$host" || "$host" == "*" ]] && host=localhost
ok=""
for _ in $(seq 1 20); do
    if curl -fsS -o /dev/null -H "Host: $host" -H "X-Forwarded-Proto: https" http://127.0.0.1:5000/robots.txt; then
        ok=1; break
    fi
    sleep 1
done
if [[ -n "$ok" ]]; then
    echo ">>> DeepWeb działa na 127.0.0.1:5000. Skonfiguruj Nginx lub Apache (pliki w nginx/ i apache/)."
else
    echo ">>> Usługa nie odpowiada. Sprawdź: journalctl -u deepweb -n 50"
    exit 1
fi
