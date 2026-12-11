#!/usr/bin/env bash
# BUG-19: Print days until TLS cert expiry; exit 1 if <21 days, 2 if <7 or expired.
set -euo pipefail

HOSTS=("appointza.com" "www.appointza.com" "napz.appointza.com")
if [[ $# -gt 0 ]]; then
  HOSTS=("$@")
fi

worst=9999
status=0

for host in "${HOSTS[@]}"; do
  end_date="$(echo | openssl s_client -servername "$host" -connect "${host}:443" 2>/dev/null \
    | openssl x509 -noout -enddate 2>/dev/null | cut -d= -f2 || true)"
  if [[ -z "$end_date" ]]; then
    echo "$host: UNABLE_TO_READ_CERT"
    status=2
    continue
  fi
  end_epoch="$(date -d "$end_date" +%s)"
  now_epoch="$(date +%s)"
  days=$(( (end_epoch - now_epoch) / 86400 ))
  echo "$host: $days days (expires $end_date)"
  if (( days < worst )); then
    worst=$days
  fi
  if (( days < 7 )); then
    status=2
  elif (( days < 21 && status != 2 )); then
    status=1
  fi
done

echo "worst=$worst days; exit_status=$status"
exit $status
