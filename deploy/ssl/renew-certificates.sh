#!/usr/bin/env bash
# BUG-19: Renew Let's Encrypt certificates (safe to run repeatedly).
# Wildcard certs need DNS-01; certbot renew uses the same authenticator as issuance.
set -euo pipefail

LOG_FILE="/var/log/appointza-cert-renew.log"
HOOK_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
RELOAD_HOOK="${HOOK_DIR}/reload-nginx.sh"

mkdir -p "$(dirname "$LOG_FILE")"
touch "$LOG_FILE"
chmod 640 "$LOG_FILE" 2>/dev/null || true

{
  echo "==== $(date -u +%Y-%m-%dT%H:%M:%SZ) appointza cert renew start ===="
  if [[ ! -x "$RELOAD_HOOK" ]]; then
    chmod +x "$RELOAD_HOOK" || true
  fi
  certbot renew --deploy-hook "$RELOAD_HOOK"
  echo "==== $(date -u +%Y-%m-%dT%H:%M:%SZ) appointza cert renew done ===="
} >>"$LOG_FILE" 2>&1
