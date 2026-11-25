"use client";

import { Clock, FlaskConical, Pill, Plus, X } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { getCodeBatch } from "@/lib/api/codes";
import { DEFAULT_HINTS } from "@/lib/constants/emr-hints";
import { addIcdLine, icdLines } from "@/lib/utils/icd-lines";
import {
  CLS_DISMISSED_KEY, DISCHARGE_EDITED_KEY, appendHint, dismissedCls, formatIcdLine, manualClsLines, parseIcdLine,
  setInitialDiagnosis, type ClsBadge, type IcdLine,
} from "@/lib/utils/emr-outpatient";
import { cn } from "@/lib/utils";
import type { EmrFormValues } from "@/lib/api/types";
import { IcdRows } from "./IcdRows";

export interface OutpatientRecordFormProps {
  values: EmrFormValues;
  onValues: (next: EmrFormValues) => void;
  chiefComplaint: string;
  onChiefComplaint: (v: string) => void;
  readOnly: boolean;
  /** Bệnh án đã ký nhưng lượt khám chưa có lý do đến khám: vẫn cho nhập để kết thúc khám được */
  chiefReadOnly: boolean;
  isAdmin: boolean;
  /** Đã ký: hiện đúng tóm tắt CLS đã lưu, không lấy kết quả mới */
  signed: boolean;
  showErrors: boolean;
  /** Thuốc đã xử trí, mỗi thuốc một dòng (chỉ đọc) */
  drugText: string;
  drugError: boolean;
  cls: ClsBadge[];
  clsPending: { count: number; names: string[] };
  hasClsOrder: boolean;
  /** Chẩn đoán chính của lượt khám: bản in dùng khi bệnh án chưa chọn riêng */
  fallbackMain?: string;
  defaultFrom?: string;
  defaultTo?: string;
  onGoTab: (tab: "cls-orders" | "cls-results" | "prescription") => void;
}

const HINT_KEYS = Object.keys(DEFAULT_HINTS);

function useHints(): Record<string, string[]> {
  const { data } = useQuery({
    queryKey: ["codes", "emr-hints"],
    queryFn: () => getCodeBatch(HINT_KEYS.map((k) => `HINT_${k.toUpperCase()}`)),
    staleTime: 30 * 60_000,
  });
  return Object.fromEntries(HINT_KEYS.map((k) => {
    const items = data?.[`HINT_${k.toUpperCase()}`];
    return [k, items?.length ? items.map((i) => i.name) : DEFAULT_HINTS[k]];
  }));
}

const text = (v: unknown) => (typeof v === "string" ? v : "");
const INPUT = "min-h-10 rounded-[10px] text-sm";

export function OutpatientRecordForm(p: OutpatientRecordFormProps) {
  const hints = useHints();
  const { values: v, readOnly } = p;
  const set = (key: string, value: unknown) => p.onValues({ ...v, [key]: value });

  const textField = (key: string, opts: { rows?: number; placeholder?: string; error?: string; label: string }) => (
    <HintText id={`emr-field-${key}`} value={text(v[key])} onChange={(x) => set(key, x)} hints={hints[key] ?? []}
      readOnly={readOnly} rows={opts.rows} placeholder={opts.placeholder} error={opts.error} label={opts.label} />
  );

  // Chẩn đoán ban đầu / phụ: mỗi dòng "Tên (MÃ)"
  const multi = (key: "chan_doan_ban_dau" | "chan_doan_ra_vien_phu", placeholder: string) => {
    const lines = icdLines(v[key]).map(parseIcdLine);
    const write = (next: string) => p.onValues(key === "chan_doan_ban_dau" ? setInitialDiagnosis(v, next) : { ...v, [key]: next });
    const join = (ls: IcdLine[]) => ls.map(formatIcdLine).join("\n");
    return (
      <IcdRows inputId={`emr-field-${key}`} lines={lines} readOnly={readOnly} placeholder={placeholder}
        onPick={(item) => write(addIcdLine(v[key], item))}
        onRename={(i, name) => write(join(lines.map((l, j) => (j === i ? { ...l, name } : l))))}
        onRemove={(i) => write(join(lines.filter((_, j) => j !== i)))} />
    );
  };

  const mainCode = text(v.chan_doan_ra_vien_icd);
  const setMain = (code: string, name: string) =>
    p.onValues({ ...v, chan_doan_ra_vien_icd: code, chan_doan_ra_vien_ten: name, [DISCHARGE_EDITED_KEY]: true });
  const missMain = p.showErrors && !mainCode && !p.fallbackMain;
  const missHistory = p.showErrors && !text(v.qua_trinh_benh_ly).trim();

  const off = new Set(dismissedCls(v));
  const badges = p.cls.filter((b) => !off.has(b.id));
  const manual = p.signed ? icdLines(v.tom_tat_kqcls) : manualClsLines(v);
  const drugs = p.drugText.split("\n").filter(Boolean);

  return (
    <div className="space-y-4 [font-family:var(--font-roboto),var(--font-sans)]" data-testid="outpatient-form">
      <Card id="emr-sec-hoi-benh">
        <Row label="Lý do đến khám" required htmlFor="emr-chief" id="emr-sec-ly-do">
          <HintText id="emr-chief" value={p.chiefComplaint} onChange={p.onChiefComplaint} hints={hints.ly_do_kham ?? []}
            readOnly={p.chiefReadOnly} label="Lý do đến khám"
            error={(p.showErrors || (p.signed && !p.chiefReadOnly)) && !p.chiefComplaint.trim() ? "Bắt buộc để kết thúc khám." : undefined} />
        </Row>
        <Row label="Quá trình bệnh lý" required htmlFor="emr-field-qua_trinh_benh_ly" id="emr-sec-iii">
          {textField("qua_trinh_benh_ly", { rows: 3, label: "Quá trình bệnh lý",
            placeholder: "Khởi phát, diễn biến, đã điều trị gì trước khi đến…", error: missHistory ? "Bắt buộc để in bệnh án." : undefined })}
        </Row>
        <Row label="Tiền sử bệnh" sub={["+ Bản thân", "+ Gia đình"]}>
          {textField("tien_su_ban_than", { label: "Tiền sử bản thân", placeholder: "Bệnh mạn tính, dị ứng, phẫu thuật" })}
          {textField("tien_su_gia_dinh", { label: "Tiền sử gia đình", placeholder: "Bệnh di truyền / mạn tính trong gia đình" })}
        </Row>
      </Card>

      <Card id="emr-sec-iv">
        <Row label="Toàn thân" htmlFor="emr-field-kham_toan_than">{textField("kham_toan_than", { rows: 3, label: "Toàn thân" })}</Row>
        <Row label="Các bộ phận" htmlFor="emr-field-kham_cac_bo_phan">{textField("kham_cac_bo_phan", { label: "Các bộ phận" })}</Row>
        <Row label="Tóm tắt kết quả cận lâm sàng">
          {badges.length + manual.length > 0 && (
            <div className="flex min-h-10 flex-wrap gap-2 rounded-[10px] border px-3 py-2" data-testid="cls-badges">
              {manual.map((l) => (
                <Badge key={`m-${l}`} label={l} onRemove={readOnly ? undefined : () => set("tom_tat_kqcls",
                  icdLines(v.tom_tat_kqcls).filter((x) => x !== l).join("\n"))} />
              ))}
              {badges.map((b) => (
                <Badge key={b.id} label={b.label} onRemove={readOnly ? undefined : () => set(CLS_DISMISSED_KEY, [...off, b.id])} />
              ))}
            </div>
          )}
          {p.clsPending.count > 0 ? (
            <EmptyBox icon={Clock} title={`Đang chờ ${p.clsPending.count} kết quả`} desc={p.clsPending.names.join(" · ")}>
              <Button type="button" variant="outline" onClick={() => p.onGoTab("cls-results")}>Xem tab Kết quả CLS</Button>
            </EmptyBox>
          ) : !p.hasClsOrder && badges.length + manual.length === 0 ? (
            <EmptyBox icon={FlaskConical} title="Chưa có kết quả cận lâm sàng" desc="Chưa chỉ định xét nghiệm hay chẩn đoán hình ảnh cho lần khám này">
              {!readOnly && <Button type="button" variant="outline" className="gap-1.5" onClick={() => p.onGoTab("cls-orders")}><Plus className="h-4 w-4" aria-hidden="true" />Chỉ định CLS</Button>}
            </EmptyBox>
          ) : badges.length + manual.length === 0 ? (
            <p className="text-sm text-muted-foreground">Không có kết quả nào trong tóm tắt.</p>
          ) : null}
        </Row>
      </Card>

      <Card id="emr-sec-chan-doan">
        <Row label="Chẩn đoán ban đầu">{multi("chan_doan_ban_dau", "Tìm ICD theo mã hoặc tên bệnh…")}</Row>
        <Row label="Đã xử trí (thuốc, chăm sóc)">
          {drugs.length > 0 ? (
            <ul className="space-y-1 rounded-[10px] bg-muted/60 px-3 py-2 text-sm" data-testid="emr-drugs">
              {drugs.map((d) => (
                <li key={d} className="flex gap-2"><Pill className="mt-0.5 h-4 w-4 shrink-0 text-primary" aria-hidden="true" />{d}</li>
              ))}
            </ul>
          ) : (
            <EmptyBox icon={Pill} title={p.drugError ? "Không tải được đơn thuốc" : "Chưa có thuốc xử trí"}
              desc="Thuốc tự hiện ở đây sau khi đơn được ký ở tab Xử trí thuốc">
              {!readOnly && <Button type="button" className="gap-1.5" onClick={() => p.onGoTab("prescription")}><Plus className="h-4 w-4" aria-hidden="true" />Thêm thuốc</Button>}
            </EmptyBox>
          )}
          <p className="text-[13px] font-medium">Chăm sóc, xử trí khác</p>
          {textField("da_xu_ly", { label: "Chăm sóc, xử trí khác", placeholder: "Tư vấn, chăm sóc, hẹn tái khám…" })}
        </Row>
        <Row label="Chẩn đoán khi ra viện" required id="emr-sec-chan-doan-chinh">
          <p className="text-[13px] font-medium">Chẩn đoán chính</p>
          <IcdRows inputId="bv01-icd" readOnly={readOnly} placeholder="Tìm ICD theo mã hoặc tên bệnh…" invalid={missMain}
            lines={mainCode ? [{ code: mainCode, name: text(v.chan_doan_ra_vien_ten) }] : []}
            onPick={(r) => setMain(r.code, r.name_vi)}
            onRename={(_, name) => setMain(mainCode, name)}
            onRemove={() => setMain("", "")} />
          {missMain && <p className="text-xs text-destructive">Chọn chẩn đoán chính (kèm mã ICD).</p>}
          {!mainCode && p.fallbackMain && (
            <p className="text-xs text-muted-foreground">Chưa chọn riêng, bản in lấy chẩn đoán chính của lượt khám: {p.fallbackMain}</p>
          )}
          {/* Ô chữ của mẫu cũ: chỉ hiện khi bệnh án đã có dữ liệu (bản in vẫn đọc) */}
          {[["benh_chinh", "Bệnh chính (mẫu cũ)"], ["benh_kem_theo", "Bệnh kèm theo (mẫu cũ)"]].filter(([k]) => text(v[k])).map(([k, label]) => (
            <div key={k}><p className="text-[13px] font-medium">{label}</p>{textField(k, { label })}</div>
          ))}
          <p className="text-[13px] font-medium">Chẩn đoán phụ</p>
          {multi("chan_doan_ra_vien_phu", "Thêm chẩn đoán phụ (nếu có)…")}
        </Row>
        {p.isAdmin && (
          <Row label="Điều trị ngoại trú">
            <div className="flex flex-wrap items-center gap-2 text-sm" data-testid="emr-treatment-dates">
              Từ ngày
              <Input type="date" aria-label="Điều trị từ ngày" className={cn(INPUT, "w-40")} disabled={readOnly}
                value={text(v.dieu_tri_tu_ngay) || p.defaultFrom || ""} onChange={(e) => set("dieu_tri_tu_ngay", e.target.value)} />
              đến ngày
              <Input type="date" aria-label="Điều trị đến ngày" className={cn(INPUT, "w-40")} disabled={readOnly}
                value={text(v.dieu_tri_den_ngay) || p.defaultTo || ""} onChange={(e) => set("dieu_tri_den_ngay", e.target.value)} />
            </div>
          </Row>
        )}
      </Card>

      <Card id="emr-sec-v">
        <Row label="Phương pháp điều trị" htmlFor="emr-field-phuong_phap_dieu_tri">{textField("phuong_phap_dieu_tri", { label: "Phương pháp điều trị" })}</Row>
        <Row label="Tình trạng người bệnh ra viện" htmlFor="emr-field-tinh_trang_ra_vien">{textField("tinh_trang_ra_vien", { label: "Tình trạng người bệnh ra viện", placeholder: "Tình trạng khi ra viện…" })}</Row>
        <Row label="Hướng điều trị và các chế độ tiếp theo" htmlFor="emr-field-huong_dieu_tri_tiep_theo">{textField("huong_dieu_tri_tiep_theo", { label: "Hướng điều trị", placeholder: "Hướng điều trị, chế độ sinh hoạt, hẹn tái khám…" })}</Row>
        {/* Dữ liệu đã nhập ở bố cục cũ, nay không nhập lại: chỉ hiện để không bị khuất vì bản in vẫn dùng */}
        {[["qt_benh_ly_dien_bien", "Diễn biến lâm sàng (đã nhập trước đây)"], ["tom_tat_kqxn_cls", "Tóm tắt CLS tổng kết (đã nhập trước đây)"], ["chan_doan_noi_gioi_thieu", "Chẩn đoán nơi giới thiệu"]]
          .filter(([k]) => text(v[k])).map(([k, label]) => (
            <Row key={k} label={label}>{textField(k, { label })}</Row>
          ))}
      </Card>
    </div>
  );
}

function Card({ id, children }: { id: string; children: React.ReactNode }) {
  return <section id={id} className="scroll-mt-44 divide-y rounded-2xl border bg-card px-6 py-1">{children}</section>;
}

function Row({ label, sub, required, htmlFor, id, children }: {
  label: string; sub?: string[]; required?: boolean; htmlFor?: string; id?: string; children: React.ReactNode;
}) {
  return (
    <div id={id} className="grid scroll-mt-44 gap-x-4 gap-y-2 py-4 md:grid-cols-[190px_minmax(0,1fr)]">
      <div className="pt-2">
        <label htmlFor={htmlFor} className="text-[13px] font-semibold text-primary">
          {label}{required && <span className="ml-0.5 text-destructive">*</span>}
        </label>
        {sub && <p className="mt-1 text-[13px] text-muted-foreground">{sub.join(", ").replace(/\+ /g, "")}</p>}
      </div>
      <div className="min-w-0 space-y-2">{children}</div>
    </div>
  );
}

function HintText({ id, value, onChange, hints, readOnly, rows = 1, placeholder, error, label }: {
  id: string; value: string; onChange: (v: string) => void; hints: string[]; readOnly: boolean;
  rows?: number; placeholder?: string; error?: string; label: string;
}) {
  return (
    <div className="space-y-1.5">
      <Textarea id={id} aria-label={label} value={value} onChange={(e) => onChange(e.target.value)} disabled={readOnly}
        placeholder={placeholder} rows={Math.max(rows, value.split("\n").length)} aria-invalid={!!error}
        className={cn(INPUT, "field-sizing-content", error && "border-destructive")} />
      {error && <p className="text-xs text-destructive">{error}</p>}
      {!readOnly && hints.length > 0 && (
        <div className="flex flex-wrap items-center gap-1.5">
          <span className="text-xs text-muted-foreground">Thêm nhanh</span>
          {hints.map((h) => (
            <button key={h} type="button" onClick={() => onChange(appendHint(value, h))}
              className="inline-flex items-center gap-1 rounded-full border border-amber-300 bg-amber-50 px-2 py-0.5 text-[12.5px] text-amber-900 hover:bg-amber-100 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-200">
              <Plus className="h-3 w-3" aria-hidden="true" />{h}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

function Badge({ label, onRemove }: { label: string; onRemove?: () => void }) {
  return (
    <span className="inline-flex max-w-full items-center gap-1 rounded-full border border-primary bg-primary/5 px-2.5 py-0.5 text-[12.5px] text-primary">
      <span className="min-w-0 break-words">{label}</span>
      {onRemove && <button type="button" onClick={onRemove} aria-label={`Bỏ khỏi tóm tắt: ${label}`}><X className="h-3.5 w-3.5" aria-hidden="true" /></button>}
    </span>
  );
}

function EmptyBox({ icon: Icon, title, desc, children }: { icon: React.ElementType; title: string; desc?: string; children?: React.ReactNode }) {
  return (
    <div className="flex flex-wrap items-center gap-3 rounded-[10px] border border-dashed bg-muted/40 px-4 py-2.5">
      <Icon className="h-5 w-5 shrink-0 text-muted-foreground" aria-hidden="true" />
      <div className="min-w-0 flex-1">
        <p className="text-sm font-medium">{title}</p>
        {desc && <p className="text-xs text-muted-foreground">{desc}</p>}
      </div>
      {children}
    </div>
  );
}
