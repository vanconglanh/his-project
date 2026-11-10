#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
update_changed_patients.py — 2026-11-10
========================================
Cập nhật bệnh nhân đã thay đổi bên SUNS sau 2026-10-16 (không phải mới).
Chỉ ghi đè các cột lấy từ SUNS: full_name, phone, email, gender, date_of_birth,
  occupation, ethnicity, blood_type, nationality, marital_status.
Không đụng: id (UUID), tenant_id, patient_source, created_at, deleted_at,
  id_number_enc, blind_index_*, các cột HIS tự sinh.

Cách chạy:
  python3 update_changed_patients.py [--dry-run]

Biến môi trường (giống migrate_legacy_his.py):
  HIS_SRC_HOST, HIS_SRC_PORT, HIS_SRC_USER, HIS_SRC_PASS
  HIS_DST_HOST, HIS_DST_PORT, HIS_DST_USER, HIS_DST_PASS
"""

import os
import sys
import logging
from datetime import datetime

import pymysql
import pymysql.cursors

SRC_CFG = dict(
    host=os.environ.get("HIS_SRC_HOST", "127.0.0.1"),
    port=int(os.environ.get("HIS_SRC_PORT", "13300")),
    user=os.environ.get("HIS_SRC_USER", "root"),
    password=os.environ.get("HIS_SRC_PASS", ""),
    db="diab_his",
    charset="utf8mb4",
    cursorclass=pymysql.cursors.DictCursor,
)
DST_CFG = dict(
    host=os.environ.get("HIS_DST_HOST", "127.0.0.1"),
    port=int(os.environ.get("HIS_DST_PORT", "13301")),
    user=os.environ.get("HIS_DST_USER", "root"),
    password=os.environ.get("HIS_DST_PASS", ""),
    db="prodiab_his",
    charset="utf8mb4",
    cursorclass=pymysql.cursors.DictCursor,
)

MIGRATION_TENANT_ID = 1
MIGRATION_TAG       = "LEG-IMPORT-2026"
CHANGED_AFTER       = "2026-10-16 23:59:59"  # chỉ BN cũ có LAST_UPDATED_AT > này

GENDER_MAP = {"M": "MALE", "MALE": "MALE", "F": "FEMALE", "FEMALE": "FEMALE",
              "K": "OTHER", "O": "OTHER", "OTHER": "OTHER"}

logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s %(levelname)-7s %(message)s",
    datefmt="%H:%M:%S"
)
log = logging.getLogger("update_changed")


def map_gender(v):
    if not v:
        return None
    return GENDER_MAP.get(str(v).strip().upper())


def fmt_date(v):
    if v is None:
        return None
    if hasattr(v, "strftime"):
        return v.strftime("%Y-%m-%d")
    return str(v)


def main():
    dry = "--dry-run" in sys.argv
    if dry:
        log.info("=== DRY-RUN MODE ===")

    src = pymysql.connect(**SRC_CFG)
    dst = pymysql.connect(**DST_CFG)

    # Lấy BN thay đổi sau cutoff, không phải BN mới (CREATED_AT <= CHANGED_AFTER)
    with src.cursor() as c:
        c.execute("""
            SELECT p.ID, p.MRN, p.CODE,
                   p.PATIENT_STATUS, p.BLOOD_TYPE,
                   p.OCCUPATION, p.ETHNICITY, p.MARITAL_STATUS, p.NATIONALITY,
                   p.LAST_UPDATED_AT,
                   pii.FIRST_NAME, pii.MIDDLE_NAME, pii.LAST_NAME,
                   pii.DATE_OF_BIRTH, pii.GENDER,
                   pii.PHONE_MOBILE, pii.EMAIL,
                   pii.ADDRESS_LINE1, pii.CITY
            FROM pat_patients p
            LEFT JOIN pat_pii_data pii ON pii.PATIENT_ID = p.ID
            WHERE p.STATUS = 1
              AND p.LAST_UPDATED_AT > %s
              AND p.CREATED_AT <= %s
            ORDER BY p.LAST_UPDATED_AT DESC
        """, (CHANGED_AFTER, CHANGED_AFTER))
        changed_rows = c.fetchall()

    log.info("Tìm thấy %d BN cũ có thay đổi sau %s", len(changed_rows), CHANGED_AFTER)

    updated = 0
    not_found = 0

    for row in changed_rows:
        old_id = row["ID"]
        code   = row["MRN"] or row["CODE"] or f"LEG-{old_id}"

        # Ghép full_name
        parts = [row.get("LAST_NAME") or "", row.get("MIDDLE_NAME") or "",
                 row.get("FIRST_NAME") or ""]
        full_name = " ".join(p.strip() for p in parts if p.strip()) or code

        # Phone
        phone_raw = row.get("PHONE_MOBILE") or ""
        phone = phone_raw if len(phone_raw) <= 15 and phone_raw.lstrip("+").isdigit() else None

        # Kiểm tra BN có trong đích không
        with dst.cursor() as c:
            c.execute("""
                SELECT id, full_name, phone, gender, date_of_birth
                FROM diab_his_pat_patients
                WHERE tenant_id = %s AND code = %s AND deleted_at IS NULL
            """, (MIGRATION_TENANT_ID, code))
            existing = c.fetchone()

        if not existing:
            log.warning("BN code=%s không tìm thấy trong đích (có thể bị dedup) — bỏ qua", code)
            not_found += 1
            continue

        new_full_name = full_name
        new_phone     = phone
        new_gender    = map_gender(row.get("GENDER"))
        new_dob       = fmt_date(row.get("DATE_OF_BIRTH"))

        log.info("UPDATE code=%s: name=%s phone=%s gender=%s dob=%s",
                 code, new_full_name, new_phone, new_gender, new_dob)

        if not dry:
            with dst.cursor() as c:
                c.execute("""
                    UPDATE diab_his_pat_patients
                    SET full_name    = %s,
                        phone        = %s,
                        email        = %s,
                        gender       = %s,
                        date_of_birth= %s,
                        occupation   = %s,
                        ethnicity    = %s,
                        blood_type   = %s,
                        nationality  = %s,
                        marital_status = %s,
                        updated_at   = NOW()
                    WHERE tenant_id = %s AND code = %s AND deleted_at IS NULL
                """, (
                    new_full_name,
                    new_phone,
                    row.get("EMAIL"),
                    new_gender,
                    new_dob,
                    row.get("OCCUPATION"),
                    row.get("ETHNICITY"),
                    row.get("BLOOD_TYPE"),
                    row.get("NATIONALITY", "VN")[:5] if row.get("NATIONALITY") else "VN",
                    row.get("MARITAL_STATUS"),
                    MIGRATION_TENANT_ID,
                    code,
                ))
            updated += 1

    if not dry:
        dst.commit()

    log.info("Hoàn tất: %d updated, %d not_found (dedup/bỏ qua)", updated, not_found)
    if dry:
        log.info("DRY-RUN: không có gì được ghi")


if __name__ == "__main__":
    main()
