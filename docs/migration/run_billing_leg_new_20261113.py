"""Chạy bước tạo billing lịch sử từ ChiPhi trong EMR cho các lượt LEG chưa có billing.
Idempotent: kiểm tra bill_no LIKE 'LEG-%' trước khi insert.
Áp cho tất cả lượt LEG (fix_visit_completeness idempotent skip lượt đã có).
"""
import sys, json, uuid
sys.path.insert(0, '/home/stackops')
import os, pymysql, pymysql.cursors

DST_HOST = "172.20.0.3"
DST_PORT = 3306
DST_USER = "root"
DST_PASS = os.environ.get("HIS_DST_PASS", "f70559f5de480f62b9dcfc2ae451b43b")
TENANT = 1

def uid(): return str(uuid.uuid4())

def item_type(ma_dv: str) -> str:
    ma = (ma_dv or "").upper()
    if ma.startswith("KB"):      return "SERVICE"
    if ma.startswith("THUOC"):   return "DRUG"
    if ma.startswith("XN"):      return "LAB"
    if ma.startswith("CDHA"):    return "RADIOLOGY"
    return "SERVICE"

conn = pymysql.connect(
    host=DST_HOST, port=DST_PORT, user=DST_USER, password=DST_PASS,
    db="prodiab_his", charset="utf8mb4", cursorclass=pymysql.cursors.DictCursor,
    autocommit=False
)

inserted = 0; items_total = 0; skipped = 0

with conn.cursor() as c:
    c.execute("""
        SELECT em.encounter_id, em.structured_values_json,
               enc.patient_id, enc.started_at, enc.encounter_no
        FROM diab_his_enc_emr_contents em
        JOIN diab_his_enc_encounters enc ON enc.id = em.encounter_id AND enc.tenant_id=%s
        WHERE em.tenant_id=%s AND enc.encounter_no LIKE 'LEG-%%'
          AND em.structured_values_json IS NOT NULL
    """, (TENANT, TENANT))
    rows = c.fetchall()

for row in rows:
    try:
        legacy = json.loads(row["structured_values_json"])
    except Exception:
        continue
    chi_phi = legacy.get("ChiPhi") or []
    if not chi_phi:
        continue

    enc_id = row["encounter_id"]
    bill_no = f"LEG-{row['encounter_no'].replace('LEG-', '')}"

    with conn.cursor() as c2:
        c2.execute("""
            SELECT id FROM diab_his_bil_billing
            WHERE tenant_id=%s AND encounter_id=%s AND deleted_at IS NULL
              AND (note LIKE '%%SUNS legacy%%' OR bill_no LIKE 'LEG-%%')
        """, (TENANT, enc_id))
        if c2.fetchone():
            skipped += 1
            continue

    subtotal = sum(
        float(item.get("ThanhTien") or item.get("TongCP") or 0)
        for item in chi_phi
    )
    has_bhyt = any(item.get("TinhBHYT") for item in chi_phi)
    payer = "BHYT" if has_bhyt else "SELF"
    # finalized_at = started_at (đã được 9244 chuyển sang UTC)
    finalized_at = row["started_at"]

    billing_id = uid()
    with conn.cursor() as c2:
        c2.execute("""
            INSERT INTO diab_his_bil_billing
                (id, tenant_id, patient_id, encounter_id, bill_no,
                 payer, subtotal, vat_total, discount_amount, bhyt_amount,
                 patient_payable, paid_amount, balance,
                 status, note, finalized_at, created_at, updated_at)
            VALUES (%s,%s,%s,%s,%s,
                    %s,%s,0,0,0,
                    %s,%s,0,
                    'PAID',%s,%s,NOW(),NOW())
        """, (billing_id, TENANT, row["patient_id"], enc_id, bill_no,
              payer, subtotal, subtotal, subtotal,
              "[Lịch sử SUNS legacy — thanh toán đã hoàn tất]",
              finalized_at))
        inserted += 1

    for item in chi_phi:
        ma_dv      = (item.get("MaDV") or "")[:50]
        ten_dv     = (item.get("TenDV") or "")[:255]
        so_luong   = float(item.get("SoLuong") or 1)
        don_gia    = float(item.get("DonGia") or 0)
        thanh_tien = float(item.get("ThanhTien") or item.get("TongCP") or 0)
        bhyt_ap    = bool(item.get("TinhBHYT"))
        bhyt_amt   = float(item.get("BHChi") or 0)
        with conn.cursor() as c2:
            c2.execute("""
                INSERT INTO diab_his_bil_billing_items
                    (billing_id, tenant_id, item_type, code, name,
                     quantity, unit_price, vat_rate, discount_percent,
                     line_total, bhyt_applicable, bhyt_amount, created_at)
                VALUES (%s,%s,%s,%s,%s,
                        %s,%s,0,0,
                        %s,%s,%s,NOW())
            """, (billing_id, TENANT, item_type(ma_dv), ma_dv, ten_dv,
                  so_luong, don_gia, thanh_tien,
                  1 if bhyt_ap else 0, bhyt_amt))
            items_total += c2.rowcount

conn.commit()
print(f"Billing: inserted={inserted}, items={items_total}, skipped={skipped}")
conn.close()
