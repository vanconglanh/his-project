"use client";

import { useEffect, useRef } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { useQuery } from "@tanstack/react-query";
import type { BranchRequest, BranchResponse } from "@/lib/api/branches";
import { listLegalEntities } from "@/lib/api/legal-entities";
import { useBranches } from "@/lib/hooks/use-branches";
import { useActivationConditions } from "@/lib/hooks/use-branch-admin";
import { cn } from "@/lib/utils";

const schema = z.object({
  code: z.string().min(1, "Bắt buộc"),
  name: z.string().min(1, "Bắt buộc"),
  short_name: z.string().max(100, "Tối đa 100 ký tự").optional(),
  invoice_prefix: z.string().max(30, "Tối đa 30 ký tự").optional(),
  copy_catalog_from: z.string().optional(),
  address: z.string().optional(),
  phone: z.string().optional(),
  email: z.string().email("Email không hợp lệ").optional().or(z.literal("")),
  timezone: z.string().optional(),
  cskcb_code: z.string().optional(),
  hospital_rank: z.string().optional(),
  kcb_tuyen: z.string().optional(),
  bhyt_contract_code: z.string().optional(),
  bhyt_contract_valid_from: z.string().optional(),
  bhyt_contract_valid_to: z.string().optional(),
  bhyt_enabled: z.boolean().optional(),
  dtqg_enabled: z.boolean().optional(),
  legal_entity_id: z.string().optional(),
});

type FormData = z.infer<typeof schema>;

interface Props {
  /** id gắn vào <form> để FullPageFormShell trigger submit từ ngoài */
  formId?: string;
  branch?: BranchResponse;
  onSubmit: (data: BranchRequest) => void;
  isPending?: boolean;
}

function toDateInputValue(v?: string | null): string {
  if (!v) return "";
  return v.slice(0, 10);
}

export function BranchForm({ formId, branch, onSubmit, isPending }: Props) {
  const {
    register,
    handleSubmit,
    watch,
    setValue,
    setError,
    formState: { errors },
  } = useForm<FormData>({
    resolver: zodResolver(schema) as any,
    defaultValues: branch
      ? {
          code: branch.code,
          name: branch.name,
          short_name: branch.short_name ?? "",
          invoice_prefix: branch.invoice_prefix ?? "",
          copy_catalog_from: "",
          address: branch.address ?? "",
          phone: branch.phone ?? "",
          email: branch.email ?? "",
          timezone: branch.timezone ?? "",
          cskcb_code: branch.cskcb_code ?? "",
          hospital_rank: branch.hospital_rank ?? "",
          kcb_tuyen: branch.kcb_tuyen ?? "",
          bhyt_contract_code: branch.bhyt_contract_code ?? "",
          bhyt_contract_valid_from: toDateInputValue(branch.bhyt_contract_valid_from),
          bhyt_contract_valid_to: toDateInputValue(branch.bhyt_contract_valid_to),
          bhyt_enabled: branch.bhyt_enabled ?? false,
          dtqg_enabled: branch.dtqg_enabled ?? false,
          legal_entity_id: branch.legal_entity_id ? String(branch.legal_entity_id) : "",
        }
      : {
          code: "",
          name: "",
          short_name: "",
          invoice_prefix: "",
          copy_catalog_from: "",
          address: "",
          phone: "",
          email: "",
          timezone: "",
          cskcb_code: "",
          hospital_rank: "",
          kcb_tuyen: "",
          bhyt_contract_code: "",
          bhyt_contract_valid_from: "",
          bhyt_contract_valid_to: "",
          bhyt_enabled: false,
          dtqg_enabled: false,
          legal_entity_id: "",
        },
  });

  const { data: legalEntities } = useQuery({ queryKey: ["legal-entities"], queryFn: listLegalEntities });
  // UAT R5 BUG-2: <select> dang ky truoc khi danh sach phap nhan ve nen khong nhan duoc gia tri mac dinh
  // (hien "— Pháp nhân chính —"). Khi option da render thi gan lai phap nhan hien tai cua chi nhanh.
  const currentLegalEntityId = branch?.legal_entity_id ? String(branch.legal_entity_id) : "";
  // Chi gan 1 lan de refetch (vd khi focus lai tab) khong ghi de lua chon nguoi dung vua doi.
  const legalEntityInitialized = useRef(false);
  useEffect(() => {
    if (legalEntityInitialized.current || !currentLegalEntityId || !legalEntities) return;
    legalEntityInitialized.current = true;
    setValue("legal_entity_id", currentLegalEntityId);
  }, [legalEntities, currentLegalEntityId, setValue]);
  const { data: branchList } = useBranches();
  const { data: conditions } = useActivationConditions(branch?.id);
  const codeValue = watch("code");
  const copyFrom = watch("copy_catalog_from");
  const copySourceName = copyFrom
    ? (branchList?.data ?? []).find((b) => String(b.id) === copyFrom)?.code ?? "chi nhánh khác"
    : "Danh mục pháp nhân";
  const primaryLegal = (legalEntities ?? []).find((l) => l.is_primary);
  const bhytEnabled = watch("bhyt_enabled");
  const dtqgEnabled = watch("dtqg_enabled");

  return (
    <form
      id={formId}
      onSubmit={handleSubmit((data) => {
        const { copy_catalog_from, ...rest } = data;
        if (!branch && !data.invoice_prefix?.trim()) {
          setError("invoice_prefix", { message: "Bắt buộc" });
          return;
        }
        onSubmit({
          ...rest,
          invoice_prefix: data.invoice_prefix ? data.invoice_prefix.trim().toUpperCase() : undefined,
          short_name: data.short_name?.trim() || undefined,
          copy_catalog_from_branch_id: !branch && copy_catalog_from ? Number(copy_catalog_from) : undefined,
          email: data.email || undefined,
          // UAT r3 FIG-117-E: chuỗi rỗng không parse được thành ngày ở backend (400) → gửi null
          bhyt_contract_valid_from: data.bhyt_contract_valid_from || null,
          bhyt_contract_valid_to: data.bhyt_contract_valid_to || null,
          // Rong = giu nguyen (sua) / phap nhan chinh (tao moi)
          legal_entity_id: data.legal_entity_id ? Number(data.legal_entity_id) : undefined,
        });
      })}
      className="space-y-6"
    >
      <div className="grid grid-cols-2 gap-4">
        <div className="space-y-1">
          <Label htmlFor="code">
            Mã chi nhánh <span className="text-destructive">*</span>
          </Label>
          <Input id="code" {...register("code")} aria-invalid={!!errors.code} />
          {errors.code && <p className="text-xs text-destructive">{errors.code.message}</p>}
        </div>
        <div className="space-y-1">
          <Label htmlFor="name">
            Tên chi nhánh <span className="text-destructive">*</span>
          </Label>
          <Input id="name" {...register("name")} aria-invalid={!!errors.name} />
          {errors.name && <p className="text-xs text-destructive">{errors.name.message}</p>}
        </div>
        <div className="space-y-1">
          <Label htmlFor="short_name">Tên ngắn</Label>
          <Input id="short_name" placeholder="Tên ngắn dùng trên màn hình" {...register("short_name")} />
          {errors.short_name && <p className="text-xs text-destructive">{errors.short_name.message}</p>}
        </div>
        <div className="space-y-1">
          <Label htmlFor="phone">Điện thoại</Label>
          <Input id="phone" {...register("phone")} />
        </div>
        <div className="space-y-1">
          <Label htmlFor="email">Email</Label>
          <Input id="email" type="email" {...register("email")} aria-invalid={!!errors.email} />
          {errors.email && <p className="text-xs text-destructive">{errors.email.message}</p>}
        </div>
        <div className="space-y-1">
          <Label htmlFor="timezone">Múi giờ</Label>
          <Input id="timezone" placeholder="Asia/Ho_Chi_Minh" {...register("timezone")} />
        </div>
        <div className="col-span-2 space-y-1">
          <Label htmlFor="address">Địa chỉ</Label>
          <Input id="address" {...register("address")} />
        </div>
        {!branch && (
          <>
            <div className="space-y-1">
              <Label>Pháp nhân</Label>
              <Input
                readOnly
                disabled
                value={`${primaryLegal ? primaryLegal.legal_name || primaryLegal.name : "Pháp nhân chính"} (chỉ đọc)`}
              />
            </div>
            <div className="space-y-1">
              <Label>Kho</Label>
              <Input readOnly disabled value={`KHO-${(codeValue || "<mã>").toUpperCase()} · tự tạo cùng chi nhánh`} />
            </div>
            <div className="space-y-1">
              <Label htmlFor="invoice_prefix">
                Tiền tố số chứng từ <span className="text-destructive">*</span>
              </Label>
              <Input id="invoice_prefix" maxLength={30} className="uppercase" placeholder="HD-D3" {...register("invoice_prefix")} />
              {errors.invoice_prefix && <p className="text-xs text-destructive">{errors.invoice_prefix.message}</p>}
              <p className="text-xs text-muted-foreground">
                Luôn riêng cho từng chi nhánh, không trùng nhau. Hiện chỉ lưu, chưa áp dụng vào đánh số chứng từ.
              </p>
            </div>
            <div className="space-y-1">
              <Label htmlFor="copy_catalog_from">Sao chép danh mục từ</Label>
              <select
                id="copy_catalog_from"
                {...register("copy_catalog_from")}
                className="h-9 w-full rounded-md border bg-background px-3 text-sm"
              >
                <option value="">Danh mục pháp nhân</option>
                {(branchList?.data ?? []).map((b) => (
                  <option key={b.id} value={String(b.id)}>
                    {b.code} · {b.name}
                  </option>
                ))}
              </select>
            </div>
          </>
        )}
        {branch && (
          <div className="space-y-1">
            <Label htmlFor="invoice_prefix">Tiền tố số chứng từ</Label>
            <Input id="invoice_prefix" maxLength={30} className="uppercase" {...register("invoice_prefix")} />
            {errors.invoice_prefix && <p className="text-xs text-destructive">{errors.invoice_prefix.message}</p>}
          </div>
        )}
        <div className={cn("col-span-2 space-y-1", !branch && "hidden")}>
          <Label htmlFor="legal_entity_id">Pháp nhân</Label>
          <select
            id="legal_entity_id"
            {...register("legal_entity_id")}
            className="h-9 w-full rounded-md border bg-background px-3 text-sm"
          >
            <option value="">— Pháp nhân chính —</option>
            {(legalEntities ?? [])
              .filter((l) => l.is_active || String(l.id) === currentLegalEntityId)
              .map((l) => (
              <option key={l.id} value={String(l.id)}>
                {l.code} · {l.legal_name || l.name}{l.is_primary ? " (chính)" : ""}
              </option>
            ))}
          </select>
          <p className="text-xs text-muted-foreground">
            Hoá đơn và XML BHYT của chi nhánh in tên, MST, địa chỉ của pháp nhân; mã CSKCB lấy của chi nhánh.
          </p>
        </div>
      </div>

      <div className="space-y-2 rounded-lg border p-4">
        <h3 className="text-sm font-semibold">Điều kiện chuyển sang Đang hoạt động</h3>
        {branch ? (
          (conditions?.items ?? []).length === 0 ? (
            <p className="text-xs text-muted-foreground">Đang kiểm tra điều kiện...</p>
          ) : (
            <ul className="space-y-1 text-sm">
              {conditions!.items.map((it) => (
                <li key={it.key} className={it.passed ? "text-green-700" : "text-muted-foreground"}>
                  {it.passed ? "✓" : "○"} {it.label}
                  {it.detail ? ` — ${it.detail}` : ""}
                </li>
              ))}
            </ul>
          )
        ) : (
          <ul className="space-y-1 text-sm">
            <li className="text-green-700">✓ Có kho chi nhánh (tự tạo khi lưu)</li>
            <li className="text-green-700">✓ Có bản cấu hình danh mục (sao chép từ {copySourceName})</li>
            <li className="text-muted-foreground">○ Có ít nhất một nhân sự được gán (gán ở màn Nhân sự và phân quyền)</li>
          </ul>
        )}
      </div>

      <div className="space-y-4 rounded-lg border bg-muted/30 p-4">
        <h3 className="text-sm font-semibold">Thông tin BHYT / CSKCB</h3>
        <div className="grid grid-cols-2 gap-4">
          <div className="space-y-1">
            <Label htmlFor="cskcb_code">Mã CSKCB</Label>
            <Input id="cskcb_code" {...register("cskcb_code")} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="hospital_rank">Hạng bệnh viện</Label>
            <Input id="hospital_rank" {...register("hospital_rank")} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="kcb_tuyen">Tuyến KCB</Label>
            <Input id="kcb_tuyen" {...register("kcb_tuyen")} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="bhyt_contract_code">Số hợp đồng BHYT</Label>
            <Input id="bhyt_contract_code" {...register("bhyt_contract_code")} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="bhyt_contract_valid_from">Hợp đồng hiệu lực từ</Label>
            <Input
              id="bhyt_contract_valid_from"
              type="date"
              {...register("bhyt_contract_valid_from")}
            />
          </div>
          <div className="space-y-1">
            <Label htmlFor="bhyt_contract_valid_to">Hợp đồng hiệu lực đến</Label>
            <Input
              id="bhyt_contract_valid_to"
              type="date"
              {...register("bhyt_contract_valid_to")}
            />
          </div>
        </div>

        <div className="flex gap-6 flex-wrap pt-2">
          <label className="flex items-center gap-2 cursor-pointer">
            <Switch
              checked={!!bhytEnabled}
              onCheckedChange={(v) => setValue("bhyt_enabled", v)}
              aria-label="Khám BHYT"
            />
            <span className="text-sm">Khám BHYT</span>
          </label>
          <label className="flex items-center gap-2 cursor-pointer">
            <Switch
              checked={!!dtqgEnabled}
              onCheckedChange={(v) => setValue("dtqg_enabled", v)}
              aria-label="Kết nối Đơn thuốc Quốc gia"
            />
            <span className="text-sm">Kết nối ĐTQG</span>
          </label>
        </div>
      </div>

      {!formId && (
        <div className="flex justify-end gap-2">
          <Button type="submit" disabled={isPending}>
            {isPending ? "Đang lưu..." : branch ? "Cập nhật" : "Tạo chi nhánh"}
          </Button>
        </div>
      )}
    </form>
  );
}
