-- Migration 9246: Gán doctor_id cho 31 lượt LEG từ structured_values_json.ToaThuoc[0].BacSiChiDinh
-- Nguồn: HIS EMR diab_his_enc_emr_contents.structured_values_json
-- Ngày: 2026-11-13
-- Idempotent: WHERE doctor_id IS NULL

START TRANSACTION;

-- LEG-655: BSCKI. BÙI THỊ HUỲNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-655' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-655' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-656: BSCKI. BÙI THỊ HUỲNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-656' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-656' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-657: BSCKI. Truong Lan Dai
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='dai.truong@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-657' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-657' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-658: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-658' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-658' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-661: BSCKI. Tran Vu Lan Huong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='huong.tran@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-661' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-661' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-665: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-665' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-665' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-666: BSCKI. BUI THI HUYNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-666' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-666' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-667: BS. Dinh Nguyen Phuong Khanh
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='khanh.dinh@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-667' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-667' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-671: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-671' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-671' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-672: BSCKI. BUI THI HUYNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-672' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-672' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-676: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-676' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-676' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-682: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-682' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-682' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-683: TS BS. Ly Dai Luong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='bsluong@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-683' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-683' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-684: TS BS. Ly Dai Luong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='bsluong@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-684' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-684' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-686: BSCKI. BUI THI HUYNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-686' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-686' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-688: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-688' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-688' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-693: BSCKI. BUI THI HUYNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-693' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-693' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-696: BSCKI. Tran Vu Lan Huong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='huong.tran@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-696' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-696' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-697: BSCKI. Tran Vu Lan Huong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='huong.tran@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-697' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-697' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-699: BSCKI. BUI THI HUYNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-699' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-699' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-702: Nguyen Ngoc Minh Chi → ThS BS. Nguyen Kim Chi (bac si)
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-702' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-702' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-705: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-705' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-705' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-707: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-707' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-707' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-708: BS. Dinh Nguyen Phuong Khanh
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='khanh.dinh@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-708' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-708' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-710: BSCKI. BUI THI HUYNH ANH
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='anh.bui@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-710' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-710' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-712: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-712' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-712' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-713: BSCKI. Tran Vu Lan Huong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='huong.tran@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-713' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-713' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-714: BSCKI. Tran Vu Lan Huong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='huong.tran@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-714' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-714' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-716: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-716' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-716' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-718: TS BS. Ly Dai Luong
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='bsluong@diab.com.vn' AND tenant_id=1) WHERE encounter_no='LEG-718' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-718' AND p.tenant_id=1 AND p.doctor_id IS NULL;

-- LEG-723: ThS BS. Nguyen Kim Chi
UPDATE diab_his_enc_encounters SET doctor_id=(SELECT id FROM diab_his_sec_users WHERE email='chi.nguyen@diab.vn' AND tenant_id=1) WHERE encounter_no='LEG-723' AND tenant_id=1 AND doctor_id IS NULL;
UPDATE diab_his_pha_prescriptions p JOIN diab_his_enc_encounters x ON x.id=p.encounter_id SET p.doctor_id=x.doctor_id WHERE x.encounter_no='LEG-723' AND p.tenant_id=1 AND p.doctor_id IS NULL;

COMMIT;
