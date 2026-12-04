#!/usr/bin/env bash
# Buduje paczkę dla serwera Linux (na dowolnym komputerze z .NET SDK).
# Wynik: publish/deepweb-linux-<arch>.tar.gz — nie wymaga instalowania .NET na serwerze.
# Użycie: deploy/publish.sh [x64|arm64]
set -euo pipefail

arch="${1:-x64}"
root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/publish/linux-$arch"

rm -rf "$out"
dotnet publish "$root/DeepWeb.Web/DeepWeb.Web.csproj" -c Release -r "linux-$arch" --self-contained true \
    -p:PublishSingleFile=false -o "$out/app"

# Dane strony nigdy nie trafiają do paczki z kodem.
rm -rf "$out/app/wwwroot/uploads" "$out/app/wwwroot/themes" "$out/app/App_Data"
rm -f "$out/app/appsettings.Development.json" "$out/app"/*.db*

cp "$root/deploy/deepweb.service" "$root/deploy/deepweb.env.example" "$root/deploy/install.sh" "$root/deploy/backup.sh" "$out/"
cp -r "$root/deploy/nginx" "$root/deploy/apache" "$out/"

tar -czf "$root/publish/deepweb-linux-$arch.tar.gz" -C "$out" .
echo "Gotowe: publish/deepweb-linux-$arch.tar.gz"
