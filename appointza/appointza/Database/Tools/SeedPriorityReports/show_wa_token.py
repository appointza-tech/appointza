#!/usr/bin/env python3
import base64
import hashlib
import sys

import psycopg2
from cryptography.hazmat.primitives.ciphers.aead import AESGCM

CS = sys.argv[1]
MATERIAL = sys.argv[2]
PASTED = sys.argv[3] if len(sys.argv) > 3 else ""

conn = psycopg2.connect(CS)
cur = conn.cursor()
cur.execute(
    """
    SELECT encrypted_value
    FROM integration_secrets s
    JOIN organization_integrations i ON i.id = s.integration_id
    WHERE i.provider = 'whatsapp' AND s.secret_type = 'access_token'
    ORDER BY s.id DESC
    LIMIT 1
    """
)
row = cur.fetchone()
if not row:
    print("NO_SECRET")
    raise SystemExit(1)
dbv = row[0]
print("same_as_paste", dbv == PASTED)
print("db_len", len(dbv), "paste_len", len(PASTED))
if PASTED and dbv != PASTED:
    for i, (a, b) in enumerate(zip(dbv, PASTED)):
        if a != b:
            print("first_diff_at", i, "db", repr(a), "paste", repr(b))
            print("db_slice", repr(dbv[max(0, i - 5) : i + 6]))
            print("paste_slice", repr(PASTED[max(0, i - 5) : i + 6]))
            break
    else:
        print("common_prefix_equal_lengths_differ")

key = hashlib.sha256(MATERIAL.strip().encode("utf-8")).digest()
payload = base64.b64decode(dbv)
token = AESGCM(key).decrypt(payload[:12], payload[28:] + payload[12:28], None).decode("utf-8")
print("TOKEN_BEGIN")
print(token)
print("TOKEN_END")
conn.close()
