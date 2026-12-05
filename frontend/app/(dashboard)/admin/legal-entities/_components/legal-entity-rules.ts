/** Quy tắc validate phía FE cho cấu hình pháp nhân (khớp backend LegalEntityRules). */
export const LegalEntityRules = {
  /** MST: trống, 10 số, hoặc 13 số (có thể có dấu gạch sau 10 số đầu). */
  isValidTaxCode(v: string): boolean {
    const t = v.trim();
    if (!t) return true;
    const s = t.length === 14 && t[10] === "-" ? t.slice(0, 10) + t.slice(11) : t;
    return /^[0-9]{10}([0-9]{3})?$/.test(s);
  },

  /** Trả về thông báo lỗi hoặc null nếu hợp lệ. */
  validate(taxCode: string, debtDays: string, petty: string): string | null {
    if (!LegalEntityRules.isValidTaxCode(taxCode)) return "Mã số thuế phải gồm 10 hoặc 13 chữ số.";
    if (!(Number(debtDays) >= 0) || debtDays.trim() === "") return "Hạn thanh toán công nợ phải là số không âm.";
    if (!(Number(petty) >= 0) || petty.trim() === "") return "Mức petty cash phải là số không âm.";
    return null;
  },
};
