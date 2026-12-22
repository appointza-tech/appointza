import psycopg2

sql_path = r"D:\aravindan\project\appointza\appointza\appointza\Database\whatsapp_crm_drip_sequences.sql"
with open(sql_path, encoding="utf-8") as f:
    sql = f.read()

conn = psycopg2.connect(
    host="65.0.242.120",
    port=5432,
    user="postgres",
    password="abc123",
    dbname="APPOINTZA",
    sslmode="require",
)
conn.autocommit = True
cur = conn.cursor()
cur.execute(sql)
cur.execute(
    """
SELECT table_name FROM information_schema.tables
WHERE table_schema='public' AND table_name LIKE 'whatsapp_drip%'
ORDER BY 1
"""
)
print("tables:", [r[0] for r in cur.fetchall()])
cur.close()
conn.close()
print("migration ok")
