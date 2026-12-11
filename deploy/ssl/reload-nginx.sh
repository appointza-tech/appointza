#!/usr/bin/env bash
# BUG-19: certbot deploy-hook — reload nginx only if config test passes.
set -euo pipefail
nginx -t
systemctl reload nginx
