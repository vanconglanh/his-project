import { z } from "zod";

const PHONE_VN = /^(\+84|0)\d{9,10}$/;
const ID_NUMBER = /^\d{9}$|^\d{12}$/;

// Danh sách fallback (offline/SSR) — nguồn thật lấy từ API /codes/{groupId} (useCodes).
// Không còn dùng làm z.enum() chặn giá trị — BE là nguồn sự thật cho danh mục.
export const PATIENT_TYPES = ["SERVICE", "BHYT", "FREE", "CONTRACT"] as const;
export const MARITAL_STATUSES = ["SINGLE", "MARRIED", "DIVORCED", "WIDOWED", "OTHER"] as const;
export const VISIT_TYPES = ["FIRST_VISIT", "RE_EXAM", "RE_EXAM_IN_PACKAGE"] as const;

export const CUSTOMER_SOURCES = ["WALK_IN", "REFERRAL", "B2B", "MKT"] as const;

export type PatientType = string;
export type MaritalStatus = string;
export type VisitType = string;

export const BLOOD_TYPES = ["A_POS", "A_NEG", "B_POS", "B_NEG", "AB_POS", "AB_NEG", "O_POS", "O_NEG", "UNKNOWN"] as const;

/**
 * API trả null / mã cũ dạng "A+" cho nhóm máu -> z.enum().optional() không nhận, form bị chặn lưu
 * mà không hiện lỗi. Chuẩn hoá trước khi đổ vào form.
 */
export function normalizeBloodType(v?: string | null): (typeof BLOOD_TYPES)[number] | undefined {
  if (!v) return undefined;
  const code = v.trim().toUpperCase().replace(/\+$/, "_POS").replace(/-$/, "_NEG");
  return BLOOD_TYPES.find((b) => b === code);
}

const patientBaseSchema = z.object({
  full_name: z.string().min(2, "Họ tên tối thiểu 2 ký tự").max(200),
  // Cam chốt: chỉ Nam/Nữ. Hồ sơ cũ lưu OTHER được chặn lưu tới khi chọn lại (PatientEditorLayout)
  gender: z.enum(["MALE", "FEMALE"]).optional(),
  dob_year_only: z.boolean().optional(),
  date_of_birth: z
    .string()
    .optional()
    .refine((v) => !v || new Date(v) < new Date(), {
      message: "Ngày sinh phải trước hôm nay",
    })
    .refine(
      (v) => {
        if (!v) return true;
        // BM-81: ngày sinh không được quá 150 năm trong quá khứ
        const minDate = new Date();
        minDate.setFullYear(minDate.getFullYear() - 150);
        return new Date(v) >= minDate;
      },
      { message: "Ngày sinh không hợp lệ (tối đa 150 tuổi)" }
    ),
  id_number: z
    .string()
    .optional()
    .refine((v) => !v || ID_NUMBER.test(v), {
      message: "CMND 9 số hoặc CCCD 12 số",
    }),
  phone: z
    .string()
    .optional()
    .refine((v) => !v || PHONE_VN.test(v), {
      message: "Số điện thoại VN không hợp lệ",
    }),
  email: z.string().email("Email không hợp lệ").optional().or(z.literal("")),
  occupation: z.string().optional(),
  ethnicity: z.string().optional(),
  blood_type: z
    .enum(BLOOD_TYPES)
    .optional(),
  province_code: z.string().max(100, "Tối đa 100 ký tự").optional(),
  district_code: z.string().max(100, "Tối đa 100 ký tự").optional(),
  ward_code: z.string().max(100, "Tối đa 100 ký tự").optional(),
  street: z.string().optional(),
  // SUNS Phase 1 fields
  id_card_issued_date: z
    .string()
    .optional()
    .refine((v) => !v || new Date(v) < new Date(), {
      message: "Ngày cấp phải trước hôm nay",
    }),
  id_card_issued_place: z.string().max(255).optional(),
  nationality: z.string().optional().default("VN"),
  patient_type: z.string().min(1, "Vui lòng chọn đối tượng").optional().default("SERVICE"),
  marital_status: z.string().optional(),
  visit_type: z.string().min(1, "Vui lòng chọn hình thức đến khám").optional().default("FIRST_VISIT"),
  // BM-91: nguồn khách
  customer_source: z.string().max(20).optional(),
  customer_source_detail: z.string().max(255).optional().nullable(),
  // BM-94: dịch vụ khám (category EXAM), không bắt buộc
  exam_service_id: z.string().optional().nullable(),
  // BM-89: liên hệ khẩn cấp / người giám hộ (không bắt buộc)
  guardian_full_name: z.string().max(200).optional(),
  guardian_relationship: z.string().optional(),
  guardian_phone: z
    .string()
    .optional()
    .refine((v) => !v || PHONE_VN.test(v), { message: "Số điện thoại VN không hợp lệ" }),
  guardian_id_number: z
    .string()
    .optional()
    .refine((v) => !v || ID_NUMBER.test(v), { message: "CMND 9 số hoặc CCCD 12 số" }),
});

const filled = (v?: string) => !!v && v.trim() !== "";

export const patientSchema = patientBaseSchema.superRefine((v, ctx) => {
  if (v.dob_year_only && !filled(v.date_of_birth)) {
    ctx.addIssue({ code: "custom", path: ["date_of_birth"], message: "Nhập năm sinh gồm 4 chữ số" });
  }
  // BM-91: REFERRAL/B2B bắt buộc nhập chi tiết nguồn khách
  if ((v.customer_source === "REFERRAL" || v.customer_source === "B2B") && !filled(v.customer_source_detail ?? undefined)) {
    ctx.addIssue({
      code: "custom",
      path: ["customer_source_detail"],
      message: v.customer_source === "REFERRAL" ? "Vui lòng nhập mã/tên người giới thiệu" : "Vui lòng nhập tên công ty",
    });
  }
  // BM-89: chỉ khi đã nhập một phần thông tin người liên hệ thì cần đủ họ tên + số điện thoại
  const anyGuardian =
    filled(v.guardian_full_name) ||
    filled(v.guardian_phone) ||
    filled(v.guardian_relationship) ||
    filled(v.guardian_id_number);
  if (anyGuardian) {
    if (!filled(v.guardian_full_name)) {
      ctx.addIssue({ code: "custom", path: ["guardian_full_name"], message: "Vui lòng nhập họ tên người liên hệ" });
    }
    if (!filled(v.guardian_phone)) {
      ctx.addIssue({ code: "custom", path: ["guardian_phone"], message: "Vui lòng nhập số điện thoại người liên hệ" });
    }
  }
});

export type PatientFormValues = z.infer<typeof patientSchema>;

// BM-81: khi TAO benh nhan moi bat buoc toi thieu ngay sinh. Form Edit van dung patientSchema
// (date_of_birth optional) de khong lam vo viec sua benh nhan cu chua co ngay sinh.
export const createPatientSchema = patientSchema.refine(
  (v) => !!v.date_of_birth && v.date_of_birth.trim() !== "",
  { message: "Vui lòng nhập ngày sinh", path: ["date_of_birth"] }
);
