# Deploy-Standard für persönliche Apps

Gilt für alle Docker-Apps von budul100 auf dem NetCup-Server (Debian, ARM64). Referenz-Umsetzungen: PubQuizCreator, PubQuizMaster, SongCollector. Neue Apps und Umbauten richten sich danach, Abweichungen werden als Tech Debt benannt.

## Ablauf

| Schritt | Was | Wo |
|---|---|---|
| 1 | Push auf `main` | GitHub, Repo `budul100/<App>` |
| 2 | `build.yml`: (Tests), Image bauen für `linux/arm64`, Push nach `ghcr.io/budul100/<app>:latest` und `:<sha>` | GitHub Actions |
| 3 | SSH-Step: `cd /opt/<app> && ./update.sh` | Server, Secrets `SERVER_HOST`, `SERVER_SSH_KEY` |
| 4 | `update.sh`: `pre-deploy.sh` (Backup), `docker compose pull`, `up -d --no-build --remove-orphans`, `image prune -f` | Server |
| 5 | Komodo zeigt den Stack (Status, Logs, manueller Deploy), Dozzle die Logs | Komodo, nur über WireGuard erreichbar |

Der Komodo-Webhook wird bewusst nicht genutzt: Core ist nicht öffentlich erreichbar, GitHub käme nicht dran. Der manuelle Weg (`./update.sh` per SSH) bleibt immer offen.

## Dateien im Repo

| Datei | Zweck |
|---|---|
| `.github/workflows/build.yml` | Build, Push, Deploy bei Push auf `main`. Test-Job nur, wenn es Tests gibt (`needs: test`) |
| `.github/workflows/deploy.yml` | Nur Deploy-Schritt, `workflow_dispatch` |
| `Dockerfile` | Multi-Stage, `ASPNETCORE_URLS=http://+:8080`, `EXPOSE 8080` |
| `.dockerignore` | `bin/`, `obj/`, `.git/`, `.github/`, `_Server/`, `docker-compose*.yml`, `*.md`, Laufzeitdaten und `.env` |
| `docker-compose.yml` | Wird 1:1 nach `/opt/<app>` kopiert, Image von ghcr, kein `build:` |
| `_Server/update.sh`, `pre-deploy.sh`, `export.sh` | Server-Skripte, werden nach `/opt/<app>` kopiert (`chmod +x`) |
| `_Helpers/` | Lokale Helper (DB-Backup/-Restore/-Rebuild), je `.bat` mit Drag-and-Drop und Pfadabfrage |
| `.gitattributes` | `*.sh text eol=lf`, sonst scheitert Bash an CRLF |

## Zentral verteilt (SolutionTemplates)

`Apply-SolutionSettings.ps1` im Repo SolutionTemplates verteilt die Standarddateien in jedes Repo mit `Dockerfile` (Bedingung `DockerApp`). Änderungen am Standard gehören dorthin, nicht in das App-Repo, sonst überschreibt das nächste Deployment sie.

| Datei im App-Repo | Modus | Hinweis |
|---|---|---|
| `.github/workflows/build.yml` | Sync | Mit Test-Job, wenn ein csproj `<IsTestProject>` enthält, sonst ohne. `APP` kommt aus dem Ordnernamen des Repos |
| `.github/workflows/deploy.yml` | Sync | `APP` wie oben |
| `_Server/update.sh`, `_Server/pre-deploy.sh` | Sync | App-unabhängig |
| `_Server/export.sh` | Sync | Variante Datenbank (`docker-compose.yml` nutzt ein postgres-, pgvector- oder postgis-Image) oder Dateien (`data/`), App-Name aus dem Ordnernamen |
| `.dockerignore` | CreateOnly | Nur der allgemeine Teil, App-spezifische Laufzeitdaten ergänzt jede App selbst. Die Zeile `_Server/` wird nachgetragen, falls sie fehlt |
| `.gitattributes` | EnsureLine | `*.sh text eol=lf` |
| `.github/deploy-standard.md` | Sync | Dieses Dokument |

Pro App bleiben `Dockerfile`, `docker-compose.yml`, `.env` und der Komodo-Stack. Der Ordnername des Repos ist der App-Name (`<app>` kleingeschrieben), sonst stimmen Workflows und Backup-Pfade nicht. Skripte aus `_Server/` brauchen auf dem Server `chmod +x`, Git überträgt das nicht von Windows.

## Secrets und SSH-Key

| Secret | Inhalt |
|---|---|
| `SERVER_HOST` | Adresse des Servers |
| `SERVER_SSH_KEY` | Privater Deploy-Key **ohne Passphrase**, komplette Datei inklusive `BEGIN` und `END` |

Secrets gelten pro Repo und werden bei jedem neuen Repo neu angelegt (Settings, Secrets and variables, Actions). Der Deploy-Key ist ein eigener Schlüssel (`github-deploy`), nicht der persönliche. Der Workflow kann keine Passphrase eintippen.

Anlegen (PowerShell), bei der Passphrase-Abfrage nur Enter drücken:

```
ssh-keygen -t ed25519 -f "$env:USERPROFILE\.ssh\github-deploy" -C github-deploy
$pub = (Get-Content "$env:USERPROFILE\.ssh\github-deploy.pub" -Raw).Trim()
ssh netcup-vps "echo '$pub' >> /root/.ssh/authorized_keys"
Get-Content "$env:USERPROFILE\.ssh\github-deploy" -Raw | Set-Clipboard
```

Den öffentlichen Teil nicht per Pipe in die Datei schreiben und `authorized_keys` nicht mit Windows-Editoren bearbeiten: Ein BOM am Dateianfang lässt SSH die erste Zeile ignorieren, CRLF stört ebenfalls. Prüfen auf dem Server: `head -c 3 /root/.ssh/authorized_keys | xxd`, bei `efbb bf` steht dort ein BOM.

## Namensschema

| Ding | Schema |
|---|---|
| Server-Ordner | `/opt/<app>` (klein geschrieben) |
| Container | `<app>-web`, bei Datenbank `<app>-db` |
| Compose-Service | gleich wie Container |
| DB, DB-User | `<app>` |
| Netzwerke | `proxynet` (extern, NPM), `<app>-internal` (intern, Web zu DB) |
| Volumes | `<app>-pgdata`, `<app>-keys`, sonst Bind-Mounts relativ (`./media`, `./data`) |
| Image | `ghcr.io/budul100/<app>:latest` |
| NPM Proxy Host | Forward Hostname `<app>-web`, Port `8080`, Access List, Force SSL |

## Server-Layout `/opt/<app>`

`docker-compose.yml`, `.env` (600, Secrets wie `DB_PASSWORD`), `update.sh`, `pre-deploy.sh`, `export.sh`, bei Bedarf `data/` oder `media/`.

## Backup-Standard

| Punkt | Wert |
|---|---|
| Auslöser | Vor jedem Update über `pre-deploy.sh` (kein Cronjob), schlägt es fehl, wird nicht deployed |
| Inhalt | DB: `pg_dump` als `.sql.gz`. Dateien: `tar.gz` des Datenordners |
| Verifikation | `gzip -t`, bei DB zusätzlich "PostgreSQL database dump complete" |
| Lokal | `/var/backups/<app>`, 7 Tage |
| Remote | `hidrive:users/budul/Backups/<App>`, die letzten 3 Stände (rclone, `RCLONE_CONFIG` gesetzt) |
| Apps mit Dateidaten | Container während des `tar` stoppen (mehrere Dateien werden zusammen geschrieben), Neustart im `trap`, damit er auch bei Fehlern wieder läuft. Bei Apps mit DB reicht `pg_dump` |
| Gestoppter Stack | Warnung, Exit 0, blockiert den ersten Deploy nicht |

## Komodo-Stack

Server lokal, Quelle "Files on Server", Run Directory `/opt/<app>`, Compose-Datei `docker-compose.yml`, Pre Deploy `./pre-deploy.sh` (Nonzero-Exit bricht ab). Neue Stacks in die bestehende Update-Procedure und die Benachrichtigungen (ntfy) aufnehmen.

## Checkliste neue App

1. Repo anlegen, `Dockerfile` und `docker-compose.yml` aus einer Referenz-App übernehmen, `<app>` ersetzen. Danach verteilt `Apply-SolutionSettings.ps1` den Rest (siehe "Zentral verteilt")
2. GitHub-Secrets `SERVER_HOST` und `SERVER_SSH_KEY` setzen
3. Server: `/opt/<app>` anlegen, Compose, `.env` und `_Server/*.sh` kopieren, `chmod +x *.sh` (sonst `Permission denied`, Exit 126), `.env` auf 600
4. NPM: Access List und Proxy Host anlegen
5. Komodo: Stack anlegen und in die Update-Procedure aufnehmen
6. Erster Push, Build abwarten (erst danach existiert das Image, ein manuelles `docker compose pull` davor scheitert mit `not found`), ghcr-Paket prüfen (public oder `docker login ghcr.io` auf dem Server), `docker compose ps`
7. Backup einmal manuell testen: `./export.sh`, Datei in HiDrive prüfen

## Umbau einer laufenden App auf den Standard

1. Compose und `_Server/*.sh` nach `/opt/<app>` kopieren, `chmod +x *.sh`
2. Secrets und Deploy-Key einrichten
3. Pushen. `update.sh` ruft `up -d --remove-orphans` auf: Wurde der Service umbenannt, gehört der alte Container zum selben Compose-Projekt (gleicher Ordnername) und wird dadurch entfernt. Ohne das Flag liefen alter und neuer Container parallel auf denselben Daten
4. NPM: Forward Hostname auf den neuen Containernamen `<app>-web` ändern, bis dahin ist die App nicht erreichbar
5. Komodo-Stack anlegen, altes lokal gebautes Image entfernen (`docker images`), nicht mehr benötigte Docker-Contexts löschen

## Typische Fehler

| Meldung | Ursache und Fix |
|---|---|
| `ssh.ParsePrivateKey: this private key is passphrase protected` | Key mit Passphrase im Secret, einen Deploy-Key ohne Passphrase verwenden |
| `ssh: unable to authenticate` | Öffentlicher Teil fehlt in `authorized_keys` oder die Zeile hat ein BOM |
| `./update.sh: Permission denied`, Exit 126 | `chmod +x` auf dem Server fehlt |
| `failed to resolve reference ... not found` | Image noch nicht gebaut oder Paketname falsch geschrieben |
| `denied` oder `unauthorized` beim Pull | ghcr-Paket privat, auf public stellen oder `docker login ghcr.io` auf dem Server |
| `unknown shorthand flag: 'd'` | `docker compose up -d`, nicht `docker up -d` |
| Skript bricht mit `\r` oder `bad interpreter` ab | CRLF im Skript, `.gitattributes` mit `*.sh text eol=lf` prüfen |

## Optionaler Speed-up

`FROM --platform=$BUILDPLATFORM` in der Build-Stage des Dockerfiles vermeidet die QEMU-Emulation beim Restore und Publish, das Ergebnis ist plattformneutral. Wirkt sich nur auf die Build-Zeit aus.
