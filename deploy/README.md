# Wdrożenie DeepWeb na serwerze Linux (Nginx lub Apache)

Sprawdzone na Debianie 12 z Nginx i z Apache. Działa tak samo na Ubuntu 22.04/24.04 i RHEL/Fedora.

## Jak to jest zbudowane

```
Internet ──HTTPS──> Nginx / Apache (:80, :443, certyfikat Let's Encrypt)
                         │  X-Forwarded-Proto, X-Forwarded-For
                         ▼
                    DeepWeb (127.0.0.1:5000, usługa systemd, użytkownik deepweb)
```

| Ścieżka | Zawartość | Przy aktualizacji |
|---|---|---|
| `/opt/deepweb` | kod aplikacji (tylko do odczytu) | podmieniany |
| `/var/lib/deepweb/deepweb.db` | baza: artykuły, quizy, ustawienia strony | **zostaje** |
| `/var/lib/deepweb/storage` | wgrane logo/favicon (`uploads/`), motywy (`themes/`) | **zostaje** |
| `/var/lib/deepweb/keys` | klucze ciasteczek logowania (dzięki nim restart nie wylogowuje) | **zostaje** |
| `/etc/deepweb/deepweb.env` | hasło admina, domena, ścieżki (chmod 600) | **zostaje** |
| `/var/backups/deepweb` | kopie zapasowe z `deepweb-backup` | — |

Wszystko, co tworzysz na stronie, jest w `/var/lib/deepweb`: przetrwa restart, aktualizację kodu i restart serwera.

## 1. Zbuduj paczkę (na swoim komputerze)

```bash
deploy/publish.sh x64      # większość serwerów VPS
deploy/publish.sh arm64    # serwery ARM (np. Hetzner CAX, AWS Graviton, Raspberry Pi 64-bit)
scp publish/deepweb-linux-x64.tar.gz user@serwer:/tmp/
```

Paczka zawiera środowisko .NET, więc na serwerze **nie trzeba instalować .NET**.

## 2. Zainstaluj na serwerze

```bash
# Debian/Ubuntu (na RHEL/Fedora: dnf install libicu curl sqlite)
sudo apt install -y libicu-dev curl sqlite3

mkdir -p /tmp/deepweb && tar -xzf /tmp/deepweb-linux-x64.tar.gz -C /tmp/deepweb && cd /tmp/deepweb
sudo ./install.sh                     # 1. raz: tworzy /etc/deepweb/deepweb.env i kończy
sudo nano /etc/deepweb/deepweb.env    # ustaw Admin__Password i AllowedHosts (swoja domena)
sudo ./install.sh                     # 2. raz: instaluje i uruchamia usługę
```

Bez prawdziwego hasła (min. 12 znaków, nie przykładowego) aplikacja w trybie Production **nie wystartuje**:
to celowe zabezpieczenie.

## 3a. Nginx

```bash
sudo apt install -y nginx certbot python3-certbot-nginx
sudo cp nginx/deepweb.conf /etc/nginx/sites-available/deepweb.conf
sudo nano /etc/nginx/sites-available/deepweb.conf          # example.com → twoja domena
sudo ln -s /etc/nginx/sites-available/deepweb.conf /etc/nginx/sites-enabled/
sudo rm -f /etc/nginx/sites-enabled/default
sudo nginx -t && sudo systemctl reload nginx
sudo certbot --nginx -d twojadomena.pl -d www.twojadomena.pl
```

## 3b. Apache

```bash
sudo apt install -y apache2 certbot python3-certbot-apache
sudo a2enmod proxy proxy_http headers ssl rewrite
sudo cp apache/deepweb.conf /etc/apache2/sites-available/deepweb.conf
sudo nano /etc/apache2/sites-available/deepweb.conf         # example.com → twoja domena
sudo a2ensite deepweb && sudo a2dissite 000-default
sudo apachectl configtest && sudo systemctl reload apache2
sudo certbot --apache -d twojadomena.pl -d www.twojadomena.pl
```

**Certyfikat jest wymagany.** Ciasteczka logowania działają tylko po HTTPS, więc bez certbota panel admina
nie zaloguje (strona przekieruje z HTTP na HTTPS). Następnie otwórz `https://twojadomena.pl`,
zaloguj się i przejdź kreator — po jego zakończeniu pojawi się przykładowy artykuł i quiz.

## Aktualizacja

Zbuduj nową paczkę, skopiuj na serwer, rozpakuj i uruchom `sudo ./install.sh`. Skrypt przed aktualizacją
robi kopię zapasową, podmienia kod w `/opt/deepweb` (poprzednia wersja zostaje w `/opt/deepweb.old`)
i restartuje usługę. Migracje bazy uruchamiają się same przy starcie.

## Kopie zapasowe

```bash
sudo deepweb-backup                                                        # ręcznie
echo '30 3 * * * root /usr/local/bin/deepweb-backup' | sudo tee /etc/cron.d/deepweb-backup   # codziennie
```

Kopie trafiają do `/var/backups/deepweb` (14 dni; zmienne `DEEPWEB_BACKUP_DIR`, `DEEPWEB_BACKUP_KEEP_DAYS`).
Przywracanie: `sudo systemctl stop deepweb`, rozpakuj archiwum do `/var/lib/deepweb`,
`sudo chown -R deepweb:deepweb /var/lib/deepweb`, `sudo systemctl start deepweb`.
Kopiuj je też poza serwer — kopia na tym samym dysku nie chroni przed awarią dysku.

## Diagnostyka

```bash
systemctl status deepweb
journalctl -u deepweb -n 100 --no-pager
curl -I -H "Host: twojadomena.pl" http://127.0.0.1:5000/robots.txt
```

| Objaw | Przyczyna |
|---|---|
| Usługa nie startuje, w logu „Hasło administratora…” | Ustaw `Admin__Password` w `/etc/deepweb/deepweb.env` |
| 400 Bad Request | Domena nie jest w `AllowedHosts` |
| Pętla przekierowań / nie można się zalogować | Proxy nie wysyła `X-Forwarded-Proto` albo brak certyfikatu |
| 413 przy wgrywaniu motywu | Zwiększ `client_max_body_size` (Nginx) / `LimitRequestBody` (Apache) |
| 502 Bad Gateway | Aplikacja nie działa — `journalctl -u deepweb` |

Aplikacja słucha tylko na `127.0.0.1`. Nie otwieraj portu 5000 na zewnątrz: aplikacja ufa nagłówkom
`X-Forwarded-*`, więc dostęp musi przechodzić przez Nginx/Apache.
