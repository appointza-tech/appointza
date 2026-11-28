#!/usr/bin/env python3
"""Fetch WhatsApp access_token ciphertext from DB and try decrypt with jwtsecret."""
import hashlib
import base64
import sys

import psycopg2
from cryptography.hazmat.primitives.ciphers.aead import AESGCM


def decrypt(material: str, ciphertext: str) -> str:
    key = hashlib.sha256(material.strip().encode("utf-8")).digest()
    payload = base64.b64decode(ciphertext.strip())
    if len(payload) < 28:
        raise ValueError(f"payload too short: {len(payload)}")
    nonce, tag, cipher = payload[:12], payload[12:28], payload[28:]
    return AESGCM(key).decrypt(nonce, cipher + tag, None).decode("utf-8")


def main() -> int:
    cs = sys.argv[1]
    material = sys.argv[2]
    conn = psycopg2.connect(cs)
    cur = conn.cursor()
    cur.execute(
        """
        SELECT s.id, s.integration_id, s.secret_type, length(s.encrypted_value) AS len,
               left(s.encrypted_value, 40) AS prefix, right(s.encrypted_value, 20) AS suffix,
               s.encrypted_value
        FROM integration_secrets s
        JOIN organization_integrations i ON i.id = s.integration_id
        WHERE i.provider = 'whatsapp' AND s.secret_type = 'access_token'
        ORDER BY s.updated_at DESC NULLS LAST, s.id DESC
        LIMIT 5
        """
    )
    rows = cur.fetchall()
    print(f"found {len(rows)} whatsapp access_token secret(s)")
    for row in rows:
        sid, iid, stype, length, prefix, suffix, enc = row
        print(f"\nid={sid} integration_id={iid} len={length}")
        print(f"prefix={prefix}...{suffix}")
        try:
            pt = decrypt(material, enc)
            print(f"DECRYPT_OK len={len(pt)} starts={pt[:12]}... ends=...{pt[-8:]}")
        except Exception as e:
            print(f"DECRYPT_FAIL {type(e).__name__}: {e}")
            # also try user's pasted blob if provided
    if len(sys.argv) > 3:
        pasted = sys.argv[3]
        print("\n--- pasted ciphertext ---")
        print(f"len_b64_chars={len(pasted)} payload={len(base64.b64decode(pasted))}")
        try:
            pt = decrypt(material, pasted)
            print(f"PASTED_DECRYPT_OK len={len(pt)}")
            print(pt)
        except Exception as e:
            print(f"PASTED_DECRYPT_FAIL {type(e).__name__}: {e}")
    conn.close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
