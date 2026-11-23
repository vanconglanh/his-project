"use client";

import type {
  UseFormRegister,
  FieldErrors,
  UseFormWatch,
  UseFormSetValue,
} from "react-hook-form";
import { useCallback, useMemo, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { Input } from "@/components/ui/input";
import { Combobox } from "@/components/ui/combobox";
import {
  CATALOG_STALE_TIME,
  useDistricts,
  useProvinces,
  useWardsByProvince,
  wardsByProvinceKey,
} from "@/lib/hooks/use-catalog";
import * as catalogApi from "@/lib/api/catalog";
import { matchProvince, parseAddress } from "@/lib/utils/address-parser";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import type { PatientFormValues } from "./patient-schema";
import { useServices } from "@/lib/hooks/use-services";
import { formatCurrency } from "@/lib/utils/format";
import { useCodeItems } from "@/lib/hooks/use-codes";
import {
  CUSTOMER_SOURCE_LABELS,
  GENDER,
  BLOOD_TYPE,
  NATIONALITY,
  MARITAL_STATUS,
  PATIENT_TYPE,
  VISIT_TYPE,
} from "@/lib/constants/code-labels";

interface PatientGeneralTabProps {
  register: UseFormRegister<PatientFormValues>;
  errors: FieldErrors<PatientFormValues>;
  watch: UseFormWatch<PatientFormValues>;
  setValue: UseFormSetValue<PatientFormValues>;
  autoFocus?: boolean;
}

function computeAge(dob: string | undefined): string {
  if (!dob) return "";
  const birth = new Date(dob);
  if (isNaN(birth.getTime())) return "";
  const today = new Date();
  let age = today.getFullYear() - birth.getFullYear();
  const m = today.getMonth() - birth.getMonth();
  if (m < 0 || (m === 0 && today.getDate() < birth.getDate())) age--;
  return age >= 0 ? `${age} tuổi` : "";
}

export function PatientGeneralTab({
  register,
  errors,
  watch,
  setValue,
  autoFocus,
}: PatientGeneralTabProps) {
  const dob = watch("date_of_birth");
  const age = computeAge(dob);
  const customerSource = watch("customer_source");

  // BM-94: danh sách dịch vụ khám (category EXAM, đang hoạt động) kèm giá
  const { data: servicesRes } = useServices({
    category: "EXAM" as never, // BE hỗ trợ EXAM; type ServiceCategory chưa liệt kê
    is_active: true,
    page_size: 100,
  });
  const examServiceItems: Record<string, string> = Object.fromEntries(
    (servicesRes?.data ?? [])
      .filter((s) => (s.category as string) === "EXAM" && s.is_active)
      .map((s) => [s.id, `${s.name} — ${formatCurrency(s.price)}`]),
  );

  // HIS-018: Dia chi = 1 o nhap tu do + 2 cap Tinh/TP -> Phuong/Xa (luu MA, hien TEN).
  // Quan/Huyen bo khoi form; ban ghi cu co district_code van hien read-only.
  const queryClient = useQueryClient();
  const provinceCode = watch("province_code") ?? "";
  const districtCode = watch("district_code") ?? "";
  const wardCode = watch("ward_code") ?? "";
  const street = watch("street") ?? "";
  const provincesQ = useProvinces();
  // Du lieu cu co the luu TEN thay vi ma -> chi goi API con khi ma cha khop danh muc.
  const provinceKnown = !!provincesQ.data?.some((p) => p.code === provinceCode);
  const districtsQ = useDistricts(provinceKnown && districtCode ? provinceCode : undefined);
  const wardsQ = useWardsByProvince(provinceKnown ? provinceCode : undefined);
  const provinceOptions = useMemo(
    () => (provincesQ.data ?? []).map((u) => ({ value: u.code, label: u.name_with_type || u.name })),
    [provincesQ.data],
  );
  const wardOptions = useMemo(() => {
    const list = wardsQ.data ?? [];
    // Danh muc cu co ten phuong trung nhau trong 1 tinh (vd "Phường 1") -> kem quan/huyen de phan biet.
    const count = new Map<string, number>();
    for (const w of list) count.set(w.name_with_type, (count.get(w.name_with_type) ?? 0) + 1);
    return list.map((w) => ({
      value: w.code,
      label:
        (count.get(w.name_with_type) ?? 0) > 1 && w.district_name
          ? `${w.name_with_type} (${w.district_name})`
          : w.name_with_type || w.name,
    }));
  }, [wardsQ.data]);
  const provinceLabel =
    provincesQ.data?.find((p) => p.code === provinceCode)?.name_with_type ?? provinceCode;
  const wardLabel = wardsQ.data?.find((w) => w.code === wardCode)?.name_with_type ?? wardCode;
  const districtLabel =
    districtsQ.data?.find((d) => d.code === districtCode)?.name_with_type ?? districtCode;

  // Noi dung o "Dia chi": null = hien dia chi ghep tu street + phuong + tinh (sau khi parse / ban ghi cu).
  const [addressDraft, setAddressDraft] = useState<string | null>(null);
  const composedAddress = [street, wardLabel, provinceLabel].filter((s) => s && s.trim()).join(", ");
  const addressText = addressDraft ?? composedAddress;
  const [parseHint, setParseHint] = useState<string | null>(null);

  const applyAddressText = useCallback(
    async (text: string) => {
      const provinces = provincesQ.data;
      if (!provinces || !text.trim()) {
        setValue("street", text.trim(), { shouldDirty: true });
        return;
      }
      const dirty = { shouldDirty: true };
      const found = matchProvince(text, provinces);
      if (!found) {
        // Khong nhan ra tinh -> giu nguyen chuoi lam so nha/duong, giu lua chon combobox hien tai.
        setValue("street", text.trim(), dirty);
        setParseHint("Không nhận ra tỉnh/thành phố — vui lòng chọn ở ô bên dưới.");
        setAddressDraft(null);
        return;
      }
      const pc = found.province.code;
      const [wards, districts] = await Promise.all([
        queryClient.fetchQuery({
          queryKey: wardsByProvinceKey(pc),
          queryFn: () => catalogApi.getWardsByProvince(pc),
          staleTime: CATALOG_STALE_TIME,
        }),
        queryClient.fetchQuery({
          queryKey: ["catalog", "districts", pc],
          queryFn: () => catalogApi.getDistricts(pc),
          staleTime: CATALOG_STALE_TIME,
        }),
      ]);
      const r = parseAddress(text, provinces, () => wards, () => districts);
      setValue("province_code", r.provinceCode ?? "", dirty);
      setValue("ward_code", r.wardCode ?? "", dirty);
      // Danh muc 2 cap: khong luu quan/huyen cho dia chi nhap moi.
      setValue("district_code", "", dirty);
      setValue("street", r.street, dirty);
      setParseHint(
        r.wardCode ? null : "Đã nhận tỉnh/thành phố; chưa xác định được phường/xã — vui lòng chọn ở ô bên dưới.",
      );
      setAddressDraft(null);
    },
    [provincesQ.data, queryClient, setValue],
  );

  // Danh muc DB-driven (API /codes/{groupId}), fallback ve hang so code-labels.ts
  // khi dang tai hoac loi (offline/SSR) de UI khong vo.
  const genderItems = Object.fromEntries(
    Object.entries(useCodeItems("GENDER", GENDER)).filter(([k]) => k === "MALE" || k === "FEMALE"),
  );
  const sourceCatalog = useCodeItems("CUSTOMER_SOURCE", CUSTOMER_SOURCE_LABELS);
  // Nguồn cũ đã ngừng dùng vẫn phải hiện để không mất giá trị đang lưu
  const sourceItems: Record<string, string> =
    customerSource && !sourceCatalog[customerSource]
      ? { ...sourceCatalog, [customerSource]: `${customerSource} (ngừng dùng)` }
      : sourceCatalog;
  const yearOnly = !!watch("dob_year_only");
  const bloodTypeItems = useCodeItems("BLOOD_TYPE", BLOOD_TYPE);
  const nationalityItems = useCodeItems("NATIONALITY", NATIONALITY);
  const maritalStatusItems = useCodeItems("MARITAL_STATUS", MARITAL_STATUS);
  const patientTypeItems = useCodeItems("PATIENT_TYPE", PATIENT_TYPE);
  const visitTypeItems = useCodeItems("VISIT_TYPE", VISIT_TYPE);

  return (
    <div className="space-y-6">
      {/* Thông tin cơ bản */}
      <div>
        <p className="text-sm font-semibold text-muted-foreground uppercase tracking-wide mb-3">
          Thông tin cá nhân
        </p>
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4">
          {/* Họ và tên – full width */}
          <div className="col-span-1 md:col-span-2 lg:col-span-4 space-y-1">
            <Label htmlFor="full_name">
              Họ và tên <span className="text-destructive">*</span>
            </Label>
            <Input
              id="full_name"
              {...register("full_name")}
              placeholder="Nguyễn Văn An"
              aria-invalid={!!errors.full_name}
              autoFocus={autoFocus}
            />
            {errors.full_name && (
              <p className="text-xs text-destructive">{errors.full_name.message}</p>
            )}
          </div>

          {/* Giới tính */}
          <div className="space-y-1">
            <Label htmlFor="gender">Giới tính</Label>
            <Select
              items={genderItems}
              value={watch("gender") ?? ""}
              onValueChange={(v) =>
                setValue("gender", v as "MALE" | "FEMALE", { shouldDirty: true })
              }
            >
              <SelectTrigger id="gender">
                <SelectValue placeholder="Chọn giới tính" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(genderItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* Ngày sinh + tuổi */}
          <div className="space-y-1">
            <Label htmlFor="date_of_birth">
              Ngày sinh
              {age && (
                <span className="ml-2 text-xs font-normal text-muted-foreground">
                  ({age})
                </span>
              )}
            </Label>
            {yearOnly ? (
              <Input
                id="date_of_birth"
                inputMode="numeric"
                maxLength={4}
                placeholder="Năm sinh, ví dụ 1960"
                defaultValue={dob?.slice(0, 4) ?? ""}
                onChange={(e) => {
                  const y = e.target.value.trim();
                  setValue("date_of_birth", /^\d{4}$/.test(y) ? `${y}-01-01` : "", { shouldDirty: true });
                }}
                aria-invalid={!!errors.date_of_birth}
              />
            ) : (
              <Input
                id="date_of_birth"
                type="date"
                {...register("date_of_birth")}
                max={new Date().toISOString().split("T")[0]}
                aria-invalid={!!errors.date_of_birth}
              />
            )}
            <label className="flex items-center gap-1.5 text-xs text-muted-foreground">
              <input
                id="dob_year_only"
                type="checkbox"
                checked={yearOnly}
                onChange={(e) => {
                  setValue("dob_year_only", e.target.checked, { shouldDirty: true });
                  // Bỏ tick -> xoá ngày giả 01/01 để bắt nhập ngày thật; tick -> giữ năm
                  setValue("date_of_birth", e.target.checked && dob ? `${dob.slice(0, 4)}-01-01` : "", { shouldDirty: true });
                }}
              />
              Chỉ biết năm sinh
            </label>
            {errors.date_of_birth && (
              <p className="text-xs text-destructive">{errors.date_of_birth.message}</p>
            )}
          </div>

          {/* Số điện thoại */}
          <div className="space-y-1">
            <Label htmlFor="phone">Số điện thoại</Label>
            <Input
              id="phone"
              {...register("phone")}
              placeholder="0912345678"
              aria-invalid={!!errors.phone}
            />
            {errors.phone && (
              <p className="text-xs text-destructive">{errors.phone.message}</p>
            )}
          </div>

          {/* Email */}
          <div className="space-y-1">
            <Label htmlFor="email">Email</Label>
            <Input
              id="email"
              type="email"
              {...register("email")}
              placeholder="email@example.com"
              aria-invalid={!!errors.email}
            />
            {errors.email && (
              <p className="text-xs text-destructive">{errors.email.message}</p>
            )}
          </div>

          {/* Nhóm máu */}
          <div className="space-y-1">
            <Label htmlFor="blood_type">Nhóm máu</Label>
            <Select
              items={bloodTypeItems}
              value={watch("blood_type") ?? ""}
              onValueChange={(v) =>
                setValue("blood_type", v as PatientFormValues["blood_type"], { shouldDirty: true })
              }
            >
              <SelectTrigger id="blood_type">
                <SelectValue placeholder="Chọn nhóm máu" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(bloodTypeItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* Nghề nghiệp */}
          <div className="space-y-1">
            <Label htmlFor="occupation">Nghề nghiệp</Label>
            <Input
              id="occupation"
              {...register("occupation")}
              placeholder="Kỹ sư, giáo viên..."
            />
          </div>

          {/* Dân tộc */}
          <div className="space-y-1">
            <Label htmlFor="ethnicity">Dân tộc</Label>
            <Input
              id="ethnicity"
              {...register("ethnicity")}
              placeholder="Kinh, Tày..."
            />
          </div>
        </div>
      </div>

      {/* Giấy tờ tùy thân */}
      <div className="space-y-3 pt-2 border-t">
        <p className="text-sm font-semibold text-muted-foreground uppercase tracking-wide">
          Giấy tờ tùy thân
        </p>
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4">
          {/* CMND/CCCD */}
          <div className="space-y-1">
            <Label htmlFor="id_number">CMND/CCCD</Label>
            <Input
              id="id_number"
              {...register("id_number")}
              placeholder="9 hoặc 12 số"
              aria-invalid={!!errors.id_number}
            />
            {errors.id_number && (
              <p className="text-xs text-destructive">{errors.id_number.message}</p>
            )}
          </div>

          {/* Ngày cấp */}
          <div className="space-y-1">
            <Label htmlFor="id_card_issued_date">Ngày cấp CMND/CCCD</Label>
            <Input
              id="id_card_issued_date"
              type="date"
              {...register("id_card_issued_date")}
              max={new Date().toISOString().split("T")[0]}
              aria-invalid={!!errors.id_card_issued_date}
            />
            {errors.id_card_issued_date && (
              <p className="text-xs text-destructive">{errors.id_card_issued_date.message}</p>
            )}
          </div>

          {/* Nơi cấp */}
          <div className="col-span-1 md:col-span-2 space-y-1">
            <Label htmlFor="id_card_issued_place">Nơi cấp</Label>
            <Input
              id="id_card_issued_place"
              {...register("id_card_issued_place")}
              placeholder="Cục Cảnh sát QLHC về TTXH - Bộ Công An"
              aria-invalid={!!errors.id_card_issued_place}
            />
            {errors.id_card_issued_place && (
              <p className="text-xs text-destructive">{errors.id_card_issued_place.message}</p>
            )}
          </div>
        </div>
      </div>

      {/* Thông tin hành chính */}
      <div className="space-y-3 pt-2 border-t">
        <p className="text-sm font-semibold text-muted-foreground uppercase tracking-wide">
          Thông tin hành chính
        </p>
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4">
          {/* Quốc tịch */}
          <div className="space-y-1">
            <Label htmlFor="nationality">Quốc tịch</Label>
            <Select
              items={nationalityItems}
              value={watch("nationality") ?? "VN"}
              onValueChange={(v) => setValue("nationality", v ?? "VN", { shouldDirty: true })}
            >
              <SelectTrigger id="nationality">
                <SelectValue placeholder="Chọn quốc tịch" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(nationalityItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* Tình trạng hôn nhân */}
          <div className="space-y-1">
            <Label htmlFor="marital_status">Tình trạng hôn nhân</Label>
            <Select
              items={maritalStatusItems}
              value={watch("marital_status") ?? ""}
              onValueChange={(v) =>
                setValue(
                  "marital_status",
                  v as PatientFormValues["marital_status"],
                  { shouldDirty: true }
                )
              }
            >
              <SelectTrigger id="marital_status">
                <SelectValue placeholder="Chọn tình trạng" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(maritalStatusItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* Đối tượng */}
          <div className="space-y-1">
            <Label htmlFor="patient_type">Đối tượng</Label>
            <Select
              items={patientTypeItems}
              value={watch("patient_type") ?? "SERVICE"}
              onValueChange={(v) =>
                setValue(
                  "patient_type",
                  v as PatientFormValues["patient_type"],
                  { shouldDirty: true }
                )
              }
            >
              <SelectTrigger id="patient_type">
                <SelectValue placeholder="Chọn đối tượng" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(patientTypeItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* BM-90: Hình thức đến khám */}
          <div className="space-y-1">
            <Label htmlFor="visit_type">Hình thức đến khám</Label>
            <Select
              items={visitTypeItems}
              value={watch("visit_type") ?? "FIRST_VISIT"}
              onValueChange={(v) =>
                setValue(
                  "visit_type",
                  v as PatientFormValues["visit_type"],
                  { shouldDirty: true }
                )
              }
            >
              <SelectTrigger id="visit_type">
                <SelectValue placeholder="Chọn hình thức đến khám" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(visitTypeItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* BM-94: Loại khám (dịch vụ khám có giá) */}
          <div className="space-y-1">
            <Label htmlFor="exam_service_id">Loại khám</Label>
            <Select
              items={examServiceItems}
              value={watch("exam_service_id") ?? ""}
              onValueChange={(v) =>
                setValue("exam_service_id", v || null, { shouldDirty: true })
              }
            >
              <SelectTrigger id="exam_service_id">
                <SelectValue placeholder="Chọn dịch vụ khám" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(examServiceItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {/* BM-91: Nguồn khách */}
          <div className="space-y-1">
            <Label htmlFor="customer_source">Nguồn khách</Label>
            <Select
              items={sourceItems}
              value={customerSource ?? ""}
              onValueChange={(v) => {
                setValue("customer_source", (v || undefined) as PatientFormValues["customer_source"], { shouldDirty: true });
                if (v !== "REFERRAL" && v !== "B2B") {
                  setValue("customer_source_detail", null, { shouldDirty: true });
                }
              }}
            >
              <SelectTrigger id="customer_source">
                <SelectValue placeholder="Chọn nguồn khách" />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(sourceItems).map(([value, label]) => (
                  <SelectItem key={value} value={value}>{label}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {(customerSource === "REFERRAL" || customerSource === "B2B") && (
            <div className="space-y-1">
              <Label htmlFor="customer_source_detail">
                {customerSource === "REFERRAL" ? "Mã/Tên người giới thiệu" : "Tên công ty"}{" "}
                <span className="text-destructive">*</span>
              </Label>
              <Input
                id="customer_source_detail"
                {...register("customer_source_detail")}
                placeholder={customerSource === "REFERRAL" ? "Mã hoặc tên người giới thiệu" : "Tên công ty đối tác"}
                aria-invalid={!!errors.customer_source_detail}
              />
              {errors.customer_source_detail && (
                <p className="text-xs text-destructive">{errors.customer_source_detail.message}</p>
              )}
            </div>
          )}
        </div>
      </div>

      {/* Địa chỉ */}
      <div className="space-y-3 pt-2 border-t">
        <p className="text-sm font-semibold text-muted-foreground uppercase tracking-wide">
          Địa chỉ
        </p>
        <div className="space-y-1">
          <Label htmlFor="address_text">Địa chỉ</Label>
          <Input
            id="address_text"
            value={addressText}
            placeholder="Dán nguyên địa chỉ, vd: 123 Lê Lợi, Phường Bến Thành, TP. Hồ Chí Minh"
            onChange={(e) => {
              setAddressDraft(e.target.value);
              setParseHint(null);
            }}
            onPaste={(e) => {
              const el = e.currentTarget;
              // Doi trinh duyet chen noi dung dan xong roi moi tach.
              setTimeout(() => void applyAddressText(el.value), 0);
            }}
            onBlur={(e) => {
              if (addressDraft !== null) void applyAddressText(e.target.value);
            }}
          />
          {parseHint ? (
            <p className="text-xs text-amber-600">{parseHint}</p>
          ) : (
            <p className="text-xs text-muted-foreground">
              Hệ thống tự nhận Tỉnh/Thành phố và Phường/Xã; phần còn lại lưu là số nhà, đường
              {street ? `: “${street}”` : ""}.
            </p>
          )}
        </div>
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div className="space-y-1">
            <Label htmlFor="province_code">Tỉnh/Thành phố</Label>
            <Combobox
              id="province_code"
              options={provinceOptions}
              value={provinceCode}
              loading={provincesQ.isLoading}
              placeholder="Chọn tỉnh/thành phố"
              searchPlaceholder="Tìm tỉnh/thành phố..."
              invalid={!!errors.province_code}
              onValueChange={(v) => {
                setValue("province_code", v, { shouldDirty: true });
                setValue("district_code", "", { shouldDirty: true });
                setValue("ward_code", "", { shouldDirty: true });
                setAddressDraft(null);
                setParseHint(null);
              }}
            />
            {errors.province_code && (
              <p className="text-xs text-destructive">{errors.province_code.message}</p>
            )}
          </div>
          <div className="space-y-1">
            <Label htmlFor="ward_code">Phường/Xã</Label>
            <Combobox
              id="ward_code"
              options={wardOptions}
              value={wardCode}
              loading={wardsQ.isLoading}
              disabled={!provinceCode}
              placeholder={provinceCode ? "Chọn phường/xã" : "Chọn tỉnh/thành trước"}
              searchPlaceholder="Tìm phường/xã..."
              invalid={!!errors.ward_code}
              onValueChange={(v) => {
                setValue("ward_code", v, { shouldDirty: true });
                // Danh muc 2 cap: doi phuong thi bo quan/huyen cu (tranh lech).
                setValue("district_code", "", { shouldDirty: true });
                setAddressDraft(null);
                setParseHint(null);
              }}
            />
            {errors.ward_code && (
              <p className="text-xs text-destructive">{errors.ward_code.message}</p>
            )}
          </div>
          {districtCode && (
            // Ban ghi cu con quan/huyen: chi hien de doi chieu, khong sua.
            <div className="space-y-1 md:col-span-2">
              <Label htmlFor="district_code_ro" className="text-muted-foreground">
                Quận/Huyện (dữ liệu cũ)
              </Label>
              <Input id="district_code_ro" value={districtLabel} readOnly disabled />
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
