# Ollama on the server

Status: 2026-11-15 (after successful test reboot)

## What runs

Ollama runs as the systemd service `ollama` directly on the host, not in Docker. It listens only on the docker0 address `172.17.0.1:11434`.

It is used by containers on the server:
- Paperless (AI attribute suggestions)
- PubQuizCreator (embeddings, duplicate check)

## Why this configuration

| Point | Implementation |
|---|---|
| Not publicly reachable | Bound to `172.17.0.1` only, not `0.0.0.0` or the public IP |
| Access from containers | ufw allows port 11434 only from the Docker networks `172.17.0.0/16` and `172.18.0.0/16` |
| Address exists at startup | Drop-in with `PartOf=docker.service`, so `docker0` has its address when Ollama binds |
| Bind address | Drop-in `zz-bind-docker0.conf` |

Note: `docker0` is usually `DOWN`, but the address `172.17.0.1` must still exist, otherwise the bind fails.

## Access from the PC (debugging only)

One-off SSH forward (PowerShell). While the window stays open, `localhost:11434` points to the server's Ollama:

```powershell
ssh -L 11434:172.17.0.1:11434 <server>
```

If a local Ollama is already running, use a different local port (e.g. `-L 11435:...`).

## Checks (server, bash)

```bash
systemctl status ollama
ss -tlnp | grep 11434
journalctl -u ollama --no-pager | tail -n 40
```

Expected: listener on `172.17.0.1:11434`, service `active`.

## Maintenance

- Ollama is updated manually, not via Komodo.
- It runs on the CPU, so LLM suggestions are slow (Paperless about 5 minutes per document).
- Ollama comes back up on its own after a reboot (verified on 2026-11-15).
