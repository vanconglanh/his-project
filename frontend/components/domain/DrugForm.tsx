"use client";

// Form Tao / Sua hang hoa theo Figma "2. Kho" > 02.1 Danh muc hang hoa (K-102..K-106)
// + Lark HIS-044 (ma tu sinh), HIS-045 (don vi chon tu danh sach, dang bao che khong bat buoc),
// HIS-046 (vat tu y te), HIS-047 (Tinh kho / Dich vu).
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Textarea } from "@/components/ui/textarea";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { useCreateDrug, useUpdateDrug } from "@/lib/hooks/use-drugs";
import { useCodeItems } from "@/lib/hooks/use-codes";
import { DRUG_FORM } from "@/lib/constants/code-labels";
import { cn } from "@/lib/utils";
import type { DrugMasterResponse, ItemType, UsageKind } from "@/lib/api/drugs";

const DRUG_UNIT_FALLBACK: Record<string, string> = {
  "Viên": "Viên", "Ống": "Ống", "Lọ": "Lọ", "Chai": "Chai", "Gói": "Gói", "Tuýp": "Tuýp",
  "Bút": "Bút", "Ml": "Ml", "Miếng": "Miếng", "Cái": "Cái", "Hộp": "Hộp", "Que": "Que", "Kim": "Kim",
};
const PACK_UNIT_FALLBACK: Record<string, string> = {
  "Hộp": "Hộp", "Chai": "Chai", "Lọ": "Lọ", "Vỉ": "Vỉ", "Túi": "Túi", "Thùng": "Thùng", "Tuýp": "Tuýp", "Gói": "Gói",
};

export const ITEM_TYPE_LABEL: Record<ItemType, string> = { THUOC: "Thuốc", TPCN: "TPCN", VATTU: "Vật tư y tế" };
const CODE_PREFIX: Record<ItemType, string> = { THUOC: "TH", TPCN: "TP", VATTU: "VT" };

const optNum = z.preprocess((v) => (v === "" || v === null || v === undefined || Number.isNaN(v) ? undefined : Number(v)), z.number().min(0, "Không được âm").optional());

const schema = z.object({
  item_type: z.enum(["THUOC", "TPCN", "VATTU"]),
  name_vi: z.string().trim().min(1, "Bắt buộc"),
  name_en: z.string().optional(),
  generic_name: z.string().optional(),
  strength: z.string().optional(),
  atc_code: z.string().optional(),
  form: z.string().optional(),
  unit: z.string().min(1, "Chọn đơn vị sử dụng"),
  pack_unit: z.string().optional(),
  pack_factor: z.preprocess((v) => (v === "" || v === undefined ? 1 : Number(v)), z.number().int("Phải là số nguyên").min(1, "Tối thiểu 1")),
  pack_desc: z.string().optional(),
  price: optNum,
  pack_price: optNum,
  pack_price_overridden: z.boolean().optional(),
  min_stock: optNum,
  track_lot: z.boolean().optional(),
  usage_kind: z.enum(["SALE", "CONSUME"]),
  manufacturer: z.string().optional(),
  country: z.string().optional(),
  dtqg_drug_code: z.string().optional(),
  requires_prescription: z.boolean().optional(),
  is_psychotropic: z.boolean().optional(),
  is_narcotic: z.boolean().optional(),
  tpcn_ingredients: z.string().optional(),
  tpcn_announce_no: z.string().optional(),
  storage_condition: z.string().optional(),
  mandatory_warning: z.string().optional(),
  allow_retail: z.boolean().optional(),
  status: z.enum(["ACTIVE", "INACTIVE"]).optional(),
});

type FormData = z.infer<typeof schema>;

interface Props {
  drug?: DrugMasterResponse;
  defaultItemType?: ItemType;
  onSuccess?: () => void;
  onCancel?: () => void;
}

const vnd = (n?: number | null) => (n == null || Number.isNaN(n) ? "" : Math.round(n).toLocaleString("vi-VN") + "đ");

function Field({ label, required, error, children, className }: {
  label: string; required?: boolean; error?: string; children: React.ReactNode; className?: string;
}) {
  return (
    <div className={cn("space-y-1", className)}>
      <Label className="text-[13px] font-medium text-foreground/80">
        {label}{required && <span className="text-destructive"> *</span>}
      </Label>
      {children}
      {error && <p className="text-xs text-destructive">{error}</p>}
    </div>
  );
}

function PickList({ items, value, onChange, placeholder }: {
  items: Record<string, string>; value?: string | null; onChange: (v: string) => void; placeholder: string;
}) {
  // Giu gia tri cu khong co trong danh muc (du lieu nhap tay truoc HIS-045) de khong mat khi sua.
  const all = value && !items[value] ? { [value]: value, ...items } : items;
  return (
    <Select items={all} value={value ?? ""} onValueChange={(v) => onChange((v as string) ?? "")}>
      <SelectTrigger><SelectValue placeholder={placeholder} /></SelectTrigger>
      <SelectContent>
        {Object.entries(all).map(([k, l]) => <SelectItem key={k} value={k}>{l}</SelectItem>)}
      </SelectContent>
    </Select>
  );
}

export function DrugForm({ drug, defaultItemType = "THUOC", onSuccess, onCancel }: Props) {
  const createDrug = useCreateDrug();
  const updateDrug = useUpdateDrug(drug?.id ?? "");
  const drugFormItems = useCodeItems("DRUG_FORM", DRUG_FORM);
  const unitItems = useCodeItems("DRUG_UNIT", DRUG_UNIT_FALLBACK);
  const packUnitItems = useCodeItems("PACK_UNIT", PACK_UNIT_FALLBACK);

  const { register, handleSubmit, setValue, watch, formState: { errors } } = useForm<FormData>({
    resolver: zodResolver(schema) as never,
    defaultValues: drug
      ? {
          item_type: drug.item_type ?? "THUOC",
          name_vi: drug.name_vi ?? "",
          name_en: drug.name_en ?? "",
          generic_name: drug.generic_name ?? "",
          strength: drug.strength ?? "",
          atc_code: drug.atc_code ?? "",
          form: drug.form ?? "",
          unit: drug.unit ?? "",
          pack_unit: drug.pack_unit ?? "",
          pack_factor: drug.pack_factor ?? 1,
          pack_desc: drug.pack_desc ?? "",
          price: drug.price ?? undefined,
          pack_price: drug.pack_price ?? undefined,
          pack_price_overridden: drug.pack_price_overridden ?? false,
          min_stock: drug.min_stock ?? undefined,
          track_lot: drug.track_lot ?? true,
          usage_kind: drug.usage_kind ?? "SALE",
          manufacturer: drug.manufacturer ?? "",
          country: drug.country ?? "",
          dtqg_drug_code: drug.dtqg_drug_code ?? "",
          requires_prescription: drug.requires_prescription ?? false,
          is_psychotropic: drug.is_psychotropic ?? false,
          is_narcotic: drug.is_narcotic ?? false,
          tpcn_ingredients: drug.tpcn_ingredients ?? "",
          tpcn_announce_no: drug.tpcn_announce_no ?? "",
          storage_condition: drug.storage_condition ?? "",
          mandatory_warning: drug.mandatory_warning ?? "",
          allow_retail: drug.allow_retail ?? false,
          status: drug.status ?? "ACTIVE",
        }
      : {
          item_type: defaultItemType,
          unit: "",
          pack_factor: 1,
          track_lot: true,
          usage_kind: "SALE",
          requires_prescription: defaultItemType === "THUOC",
          is_psychotropic: false,
          is_narcotic: false,
          allow_retail: defaultItemType === "TPCN",
          pack_price_overridden: false,
          mandatory_warning: defaultItemType === "TPCN"
            ? "Thực phẩm này không phải là thuốc, không có tác dụng thay thế thuốc chữa bệnh."
            : "",
          status: "ACTIVE",
        },
  });

  const itemType = watch("item_type");
  const unit = watch("unit");
  const packUnit = watch("pack_unit");
  const factor = Number(watch("pack_factor")) || 1;
  const packDesc = watch("pack_desc");
  const price = watch("price") as number | undefined;
  const packPrice = watch("pack_price") as number | undefined;
  const packOverridden = watch("pack_price_overridden");

  // K-105: nhap mot gia, gia con lai tu tinh theo he so; sua tay gia quy cach => ghi de.
  function onUnitPrice(v: string) {
    const n = v === "" ? undefined : Number(v);
    setValue("price", n as never);
    if (!packOverridden) setValue("pack_price", (n == null ? undefined : n * factor) as never);
  }
  function onPackPrice(v: string) {
    const n = v === "" ? undefined : Number(v);
    setValue("pack_price", n as never);
    if (n == null) { setValue("pack_price_overridden", false); return; }
    if (price == null || price === 0) {
      setValue("price", Math.round((n / factor) * 100) / 100 as never);
      setValue("pack_price_overridden", false);
    } else {
      setValue("pack_price_overridden", Math.abs(n - price * factor) > 0.5);
    }
  }
  function onFactor(v: string) {
    setValue("pack_factor", (v === "" ? 1 : Number(v)) as never);
    const f = Number(v) || 1;
    if (!packOverridden && price != null) setValue("pack_price", price * f as never);
  }

  const preview = packUnit && unit
    ? `${packUnit}${packDesc ? " " + packDesc : ` × ${factor} ${unit.toLowerCase()}`} (1 ${packUnit} = ${factor} ${unit})`
    : unit ? `Bán lẻ theo ${unit.toLowerCase()} (hệ số 1)` : "Chọn đơn vị sử dụng và đơn vị đóng gói";

  async function onSubmit(data: FormData) {
    const body = {
      ...data,
      code: drug?.code,
      form: data.form || undefined,
      pack_unit: data.pack_unit || null,
      requires_prescription: data.item_type === "THUOC" ? !!data.requires_prescription : false,
      is_psychotropic: data.item_type === "THUOC" ? !!data.is_psychotropic : false,
      is_narcotic: data.item_type === "THUOC" ? !!data.is_narcotic : false,
    };
    if (drug) await updateDrug.mutateAsync(body as never);
    else await createDrug.mutateAsync(body as never);
    onSuccess?.();
  }

  const isPending = createDrug.isPending || updateDrug.isPending;

  return (
    <form onSubmit={handleSubmit(onSubmit)} className="space-y-5">
      {/* Loai hang */}
      <Field label="Loại hàng" required>
        <div className="inline-flex rounded-lg border bg-muted/40 p-1 gap-1" role="radiogroup" aria-label="Loại hàng">
          {(Object.keys(ITEM_TYPE_LABEL) as ItemType[]).map((t) => (
            <button
              key={t}
              type="button"
              role="radio"
              aria-checked={itemType === t}
              onClick={() => {
                setValue("item_type", t);
                if (!drug) {
                  setValue("requires_prescription", t === "THUOC");
                  setValue("allow_retail", t === "TPCN");
                }
              }}
              className={cn(
                "px-4 py-1.5 text-sm rounded-md transition-colors",
                itemType === t ? "bg-primary text-primary-foreground shadow-sm" : "text-muted-foreground hover:bg-background"
              )}
            >
              {ITEM_TYPE_LABEL[t]}
            </button>
          ))}
        </div>
      </Field>

      <div className="grid grid-cols-2 gap-4">
        <Field label="Mã hàng">
          <Input
            value={drug?.code ?? ""}
            placeholder={`Tự sinh khi lưu (${CODE_PREFIX[itemType]}…)`}
            readOnly
            className="bg-muted/50 font-mono"
            aria-label="Mã hàng (tự sinh)"
          />
        </Field>
        <Field label="Biệt dược (tên thuốc)" required error={errors.name_vi?.message}>
          <Input {...register("name_vi")} aria-invalid={!!errors.name_vi} placeholder="Tên thương mại" />
        </Field>
        <Field label="Tên viết tắt">
          <Input {...register("name_en")} />
        </Field>
        <Field label="Hàm lượng">
          <Input placeholder="VD: 500mg" {...register("strength")} />
        </Field>
        <Field label={itemType === "VATTU" ? "Mô tả / thông số" : "Hoạt chất"} className="col-span-2">
          <Input placeholder={itemType === "VATTU" ? "VD: Kim 4mm, vô khuẩn" : "Nhập hoạt chất…"} {...register("generic_name")} />
        </Field>
        {itemType !== "VATTU" && (
          <Field label="Dạng bào chế">
            <PickList items={drugFormItems} value={watch("form")} onChange={(v) => setValue("form", v)} placeholder="Chọn dạng bào chế" />
          </Field>
        )}
        <Field label="Mục đích sử dụng" required>
          <Select
            items={{ SALE: "Dịch vụ (dùng để bán)", CONSUME: "Tính kho (trừ kho theo dịch vụ, không bán lẻ)" }}
            value={watch("usage_kind")}
            onValueChange={(v) => setValue("usage_kind", (v as UsageKind) ?? "SALE")}
          >
            <SelectTrigger><SelectValue /></SelectTrigger>
            <SelectContent>
              <SelectItem value="SALE">Dịch vụ (dùng để bán)</SelectItem>
              <SelectItem value="CONSUME">Tính kho (trừ kho theo dịch vụ, không bán lẻ)</SelectItem>
            </SelectContent>
          </Select>
        </Field>
      </div>

      {/* Quy cach dong goi */}
      <section className="rounded-xl border p-4 space-y-4">
        <h3 className="text-sm font-semibold">Quy cách đóng gói và giá bán</h3>
        <div className="grid grid-cols-3 gap-4">
          <Field label="Đơn vị đóng gói">
            <PickList items={packUnitItems} value={packUnit} onChange={(v) => setValue("pack_unit", v)} placeholder="Hộp, Chai…" />
          </Field>
          <Field label="SL đơn vị sử dụng" required error={errors.pack_factor?.message}>
            <Input type="number" min={1} step={1} value={watch("pack_factor") ?? 1} onChange={(e) => onFactor(e.target.value)} />
          </Field>
          <Field label="Đơn vị sử dụng" required error={errors.unit?.message}>
            <PickList items={unitItems} value={unit} onChange={(v) => setValue("unit", v, { shouldValidate: true })} placeholder="Viên, Ống…" />
          </Field>
          <Field label="Mô tả đóng gói" className="col-span-2">
            <Input placeholder="VD: 3 vỉ × 10 viên" {...register("pack_desc")} />
          </Field>
          <Field label="Tồn tối thiểu (ĐV dùng)">
            <Input type="number" min={0} {...register("min_stock")} />
          </Field>
        </div>
        <p className="text-xs text-muted-foreground rounded-md bg-muted/40 px-3 py-2">
          Hiển thị: <span className="font-medium text-foreground">{preview}</span>. Tồn kho tính theo đơn vị sử dụng.
          Nhập một giá, giá còn lại tự tính theo hệ số; ghi đè được khi bán nguyên đóng gói có giá riêng.
        </p>
        <div className="grid grid-cols-2 gap-4">
          <Field label={`Giá bán / đơn vị dùng${unit ? ` (${unit.toLowerCase()})` : ""}`} error={errors.price?.message}>
            <Input type="number" min={0} value={price ?? ""} onChange={(e) => onUnitPrice(e.target.value)} placeholder="0" />
          </Field>
          <Field label={`Giá bán / quy cách${packUnit ? ` (${packUnit.toLowerCase()})` : ""}`} error={errors.pack_price?.message}>
            <Input type="number" min={0} value={packPrice ?? ""} onChange={(e) => onPackPrice(e.target.value)} placeholder="0" />
            <p className="text-[11px] text-muted-foreground">
              {packOverridden ? "Đã ghi đè giá quy cách." : price != null ? `Tự tính: ${vnd(price * factor)}` : ""}
              {packOverridden && (
                <button type="button" className="ml-2 underline" onClick={() => { setValue("pack_price_overridden", false); setValue("pack_price", (price ?? 0) * factor as never); }}>
                  Tính lại theo hệ số
                </button>
              )}
            </p>
          </Field>
        </div>
        <label className="flex items-center gap-2 cursor-pointer">
          <Switch checked={!!watch("track_lot")} onCheckedChange={(v) => setValue("track_lot", v)} aria-label="Theo dõi lô và hạn dùng" />
          <span className="text-sm">Theo dõi lô và hạn dùng</span>
        </label>
      </section>

      {itemType === "THUOC" && (
        <section className="rounded-xl border p-4 space-y-4">
          <h3 className="text-sm font-semibold">Thông tin thuốc</h3>
          <div className="grid grid-cols-2 gap-4">
            <Field label="Mã ATC"><Input {...register("atc_code")} /></Field>
            <Field label="Mã thuốc ĐTQG"><Input {...register("dtqg_drug_code")} /></Field>
            <Field label="Nhà sản xuất"><Input {...register("manufacturer")} /></Field>
            <Field label="Nước sản xuất"><Input {...register("country")} /></Field>
          </div>
          <div className="flex gap-6 flex-wrap">
            {([
              ["requires_prescription", "Kê đơn bắt buộc"],
              ["is_psychotropic", "Hướng thần"],
              ["is_narcotic", "Gây nghiện"],
            ] as const).map(([k, l]) => (
              <label key={k} className="flex items-center gap-2 cursor-pointer">
                <Switch checked={!!watch(k)} onCheckedChange={(v) => setValue(k, v)} aria-label={l} />
                <span className="text-sm">{l}</span>
              </label>
            ))}
          </div>
        </section>
      )}

      {itemType === "TPCN" && (
        <section className="rounded-xl border p-4 space-y-4">
          <h3 className="text-sm font-semibold">Thông tin riêng của TPCN</h3>
          <div className="grid grid-cols-2 gap-4">
            <Field label="Thành phần chính" className="col-span-2">
              <Textarea rows={2} placeholder="Nhập thành phần…" {...register("tpcn_ingredients")} />
            </Field>
            <Field label="Số công bố / tiếp nhận"><Input placeholder="Nhập số…" {...register("tpcn_announce_no")} /></Field>
            <Field label="Điều kiện bảo quản"><Input placeholder="Nơi khô, dưới 30°C" {...register("storage_condition")} /></Field>
            <Field label="Cảnh báo bắt buộc" className="col-span-2">
              <Textarea rows={2} {...register("mandatory_warning")} />
            </Field>
            <Field label="Nhà sản xuất"><Input {...register("manufacturer")} /></Field>
            <Field label="Nước sản xuất"><Input {...register("country")} /></Field>
          </div>
          <label className="flex items-start gap-2 cursor-pointer">
            <Switch checked={!!watch("allow_retail")} onCheckedChange={(v) => setValue("allow_retail", v)} aria-label="Cho phép bán lẻ ngoài toa" />
            <span className="text-sm">Cho phép bán lẻ ngoài toa
              <span className="block text-xs text-muted-foreground">Hiện ở tab Bán lẻ của màn Phát thuốc.</span>
            </span>
          </label>
          <p className="text-xs text-muted-foreground">TPCN kê trên toa TPCN riêng, không chung toa với thuốc kê đơn.</p>
        </section>
      )}

      {itemType === "VATTU" && (
        <section className="rounded-xl border p-4 grid grid-cols-2 gap-4">
          <Field label="Nhà sản xuất"><Input {...register("manufacturer")} /></Field>
          <Field label="Nước sản xuất"><Input {...register("country")} /></Field>
        </section>
      )}

      <div className="flex items-center justify-between gap-2">
        <label className="flex items-center gap-2 cursor-pointer">
          <Switch
            checked={watch("status") !== "INACTIVE"}
            onCheckedChange={(v) => setValue("status", v ? "ACTIVE" : "INACTIVE")}
            aria-label="Đang dùng"
          />
          <span className="text-sm">{watch("status") === "INACTIVE" ? "Ngưng theo dõi" : "Đang dùng"}</span>
        </label>
        <div className="flex gap-2">
          {onCancel && <Button type="button" variant="ghost" onClick={onCancel}>Hủy</Button>}
          <Button type="submit" disabled={isPending}>
            {isPending ? "Đang lưu..." : drug ? "Lưu thay đổi" : "Tạo hàng hóa"}
          </Button>
        </div>
      </div>
    </form>
  );
}
