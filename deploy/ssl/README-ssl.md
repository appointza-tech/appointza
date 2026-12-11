# Appointza TLS / Let's Encrypt (BUG-19)

## Urgency (as of 11 Dec 2026)

The live certificate for `appointza.com` + `*.appointza.com` is valid **13 Oct 2026 → 11 Jan 2027 05:27 UTC**.
That is **~31 days** remaining. Let's Encrypt renews at **30 days before expiry**, so renewal is due from **~12 Dec 2026**.

This is a **wildcard** certificate and requires **DNS-01** validation (HTTP-01 cannot issue `*.appointza.com`).

Do **not** wait for expiry. Confirm auto-renewal today.

## Quick verification

```bash
# What certbot knows about
sudo certbot certificates

# Is a renew timer installed?
systemctl list-timers --all | grep -i certbot
systemctl list-timers --all | grep -i appointza

# Dry-run renew (safe; does not replace live cert unless successful end-to-end)
sudo certbot renew --dry-run

# Live expiry from the public edge
sudo bash /opt/appointza/deploy/ssl/check-cert-expiry.sh
# or from the repo checkout:
sudo bash deploy/ssl/check-cert-expiry.sh appointza.com www.appointza.com napz.appointza.com
```

`check-cert-expiry.sh` exits:

- `0` — all hosts have ≥ 21 days left
- `1` — any host has < 21 days
- `2` — any host has < 7 days or is already expired / unreadable

## Wildcard / DNS-01 notes

- Issuance and renewal for `*.appointza.com` must use a DNS plugin (e.g. certbot Cloudflare/Route53/etc.) or a manual DNS TXT workflow that your automation can complete.
- `certbot renew` reuses the **same authenticator** that was used when the cert was first issued. If issuance was DNS-01, renew stays DNS-01.
- Confirm the live lineage: `sudo certbot certificates` and inspect `/etc/letsencrypt/renewal/*.conf` for `authenticator = ...`.

## ACME challenge location (HTTP-01 hosts only)

If any non-wildcard names still use HTTP-01, nginx typically serves:

`/.well-known/acme-challenge/` → `/var/www/certbot` (or the path in your nginx SSL server blocks).

Wildcard `*.appointza.com` does **not** use that path.

## Install renew timer (preferred: systemd)

Paths below assume scripts are deployed to `/opt/appointza/deploy/ssl/`. Adjust `ExecStart=` if your checkout path differs.

```bash
sudo mkdir -p /opt/appointza/deploy/ssl
sudo cp deploy/ssl/*.sh deploy/ssl/*.service deploy/ssl/*.timer /opt/appointza/deploy/ssl/
# keep unit files under systemd:
sudo cp /opt/appointza/deploy/ssl/appointza-certbot-renew.service /etc/systemd/system/
sudo cp /opt/appointza/deploy/ssl/appointza-certbot-renew.timer /etc/systemd/system/
sudo chmod +x /opt/appointza/deploy/ssl/*.sh
# Edit ExecStart in the service if the script path is not /opt/appointza/...
sudo systemctl daemon-reload
sudo systemctl enable --now appointza-certbot-renew.timer
systemctl list-timers | grep appointza-certbot
```

Renewal logs: `/var/log/appointza-cert-renew.log`.

Deploy hook (`reload-nginx.sh`): runs `nginx -t` then `systemctl reload nginx` only if the test passes.

### Cron alternative

```bash
sudo cp deploy/ssl/appointza-certbot-renew.cron /etc/cron.d/appointza-certbot-renew
sudo chmod 644 /etc/cron.d/appointza-certbot-renew
```

## Schedule the expiry check (optional but recommended)

```bash
sudo cp deploy/ssl/appointza-cert-expiry-check.service /etc/systemd/system/
sudo cp deploy/ssl/appointza-cert-expiry-check.timer /etc/systemd/system/
# Fix ExecStart path if needed
sudo systemctl daemon-reload
sudo systemctl enable --now appointza-cert-expiry-check.timer
```

Or cron:

```bash
sudo cp deploy/ssl/appointza-cert-expiry-check.cron /etc/cron.d/appointza-cert-expiry-check
```

## After a successful renew

```bash
sudo nginx -t && sudo systemctl reload nginx
echo | openssl s_client -servername appointza.com -connect appointza.com:443 2>/dev/null | openssl x509 -noout -dates
```
