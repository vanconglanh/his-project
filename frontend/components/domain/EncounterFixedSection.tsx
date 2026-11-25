"use client";

import { useEffect, useRef, useState } from "react";
import { ChevronDown, ChevronUp, History, Upload } from "lucide-react";
import { Checkbox } from "@/components/ui/checkbox";
import { usePatientAdminInfo } from "@/lib/hooks/use-patient-admin-info";
import { bmiText, vitalAbnormal, vitalText, type InlineVitalKey, type InlineVitals } from "@/lib/hooks/use-inline-vitals";
import { cn } from "@/lib/utils";
import type { EncounterDetailResponse } from "@/lib/api/types";

const MAIN: [InlineVitalKey, string, string][] = [
  ["heart_rate_bpm", "Mạch", "lần/ph"], ["temperature_c", "Nhiệt độ", "°C"], ["bp", "Huyết áp", "mmHg"],
  ["respiratory_rate", "Nhịp thở", "lần/ph"], ["weight_kg", "Cân nặng", "kg"], ["height_cm", "Chiều cao", "cm"], ["waist_cm", "Vòng eo", "cm"],
];
const OTHER: [InlineVitalKey, string, string][] = [["spo2_percent", "SpO₂", "%"], ["glucose", "Đường huyết", "mmol/L"], ["pain_scale", "Đau", "/10"]];

const BOX = "rounded-2xl border-2 border-primary bg-card";
const TOGGLE = "inline-flex min-h-8 shrink-0 items-center gap-1 rounded-lg border px-2.5 text-xs font-medium text-primary hover:bg-accent";
const VIGA = "[font-family:var(--font-viga)]";

export interface EncounterFixedSectionProps {
  encounter: EncounterDetailResponse;
  vitals: InlineVitals;
  canViewClinical: boolean;
  canEditVitals: boolean;
  onOpenVitalHistory: () => void;
  onOpenVitalImport: () => void;
}

/** Hành chính (chỉ xem) + Sinh hiệu (nhập tại chỗ). Cuộn qua thì còn một dòng dính ở đầu, bấm Mở rộng để hiện đủ. */
export function EncounterFixedSection(props: EncounterFixedSectionProps) {
  const ref = useRef<HTMLDivElement>(null);
  const [passed, setPassed] = useState(false);
  const [expanded, setExpanded] = useState(false);

  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    // Vùng cuộn của trang là <main>; 119px = thanh hành động (61) + dòng thu gọn (58).
    // Mốc top của các thanh dính đã trừ padding của <main> (16px, từ md là 24px): trình duyệt tính sticky từ trong padding
    const io = new IntersectionObserver(([e]) => {
      const gone = !e.isIntersecting && e.boundingClientRect.top < (e.rootBounds?.top ?? 0);
      setPassed(gone);
      if (!gone) setExpanded(false);
    }, { root: el.closest("main"), rootMargin: "-119px 0px 0px 0px" });
    io.observe(el);
    return () => io.disconnect();
  }, []);

  return (
    <>
      {/* Luôn có trong DOM (cao 0) để nội dung không nhảy khi dòng thu gọn xuất hiện */}
      <div className="sticky top-[45px] z-20 !mb-0 h-0 md:top-[37px]">
        {passed && (
          <div className="max-h-[70vh] overflow-y-auto bg-background/95 pb-1.5 pt-1 backdrop-blur" data-testid="enc-fixed-compact">
            {expanded ? <FullSection {...props} onCollapse={() => setExpanded(false)} /> : <CompactLine {...props} onExpand={() => setExpanded(true)} />}
          </div>
        )}
      </div>
      <div ref={ref} data-testid="enc-fixed"><FullSection {...props} /></div>
    </>
  );
}

function CompactLine({ encounter, vitals, canViewClinical, onExpand }: EncounterFixedSectionProps & { onExpand: () => void }) {
  const a = usePatientAdminInfo(encounter);
  const v = vitals.merged.values;
  const items: [string, string, string][] = [
    ["HA", vitalText(v, "bp"), "mmHg"], ["Mạch", vitalText(v, "heart_rate_bpm"), "lần/ph"],
    ["Nhiệt độ", vitalText(v, "temperature_c"), "°C"], ["BMI", bmiText(v), "kg/m²"],
  ];
  return (
    <div className={cn(BOX, "flex h-12 items-center gap-3 px-4 text-xs")}>
      {/* Luôn một hàng để không đè lên thanh tab; hẹp quá thì vuốt ngang */}
      <div className="flex min-w-0 flex-1 items-center gap-x-3 overflow-x-auto whitespace-nowrap [scrollbar-width:none]">
      <span className="text-sm font-extrabold uppercase text-primary [font-family:var(--font-nunito)]">{a.name}</span>
      <span className="text-muted-foreground">{[a.genderText, a.dob, a.age].filter(Boolean).join(" · ")}</span>
      {canViewClinical && items.map(([label, val, unit]) => (
        <span key={label} className="whitespace-nowrap"><i className="text-muted-foreground">{label}</i> <b className={cn("text-sm font-normal text-primary", VIGA)}>{val || "—"}</b> {val && <span className="text-muted-foreground">{unit}</span>}</span>
      ))}
      </div>
      <button type="button" className={TOGGLE} onClick={onExpand}>Mở rộng <ChevronDown className="h-4 w-4" aria-hidden="true" /></button>
    </div>
  );
}

function FullSection({ encounter, vitals, canViewClinical, canEditVitals, onOpenVitalHistory, onOpenVitalImport, onCollapse }: EncounterFixedSectionProps & { onCollapse?: () => void }) {
  const a = usePatientAdminInfo(encounter);
  const [adminOpen, setAdminOpen] = useState(false);
  return (
    <div className="space-y-2.5 [font-family:var(--font-roboto),var(--font-sans)]">
      <div className={cn(BOX, "space-y-2 px-4 py-3")}>
        <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
          <span className="text-lg font-extrabold uppercase text-primary [font-family:var(--font-nunito)]">{a.name}</span>
          <span className="flex items-center gap-2 text-[13px]">
            <span className="text-muted-foreground">Giới tính</span>
            {(["MALE", "FEMALE"] as const).map((g, i) => (
              <span key={g} className="flex items-center gap-1.5"><Checkbox checked={a.gender === g} disabled aria-label={i ? "Nữ" : "Nam"} className="disabled:opacity-100" />{i + 1}. {i ? "Nữ" : "Nam"}</span>
            ))}
          </span>
          <span className="ml-auto flex items-baseline gap-2"><span className="text-[13px] text-muted-foreground">Ngày sinh</span><b className="text-xl">{[a.dob, a.age].filter(Boolean).join(" · ") || "—"}</b></span>
        </div>
        <div className="flex flex-wrap items-center gap-x-5 gap-y-1 text-[13px]">
          <span>{[a.ethnicity, a.nationality].filter(Boolean).join(" · ")}</span>
          <Info label="Điện thoại" value={a.phone} />
          <Info label="Địa chỉ" value={a.address} empty="Chưa có — bổ sung" />
          <Info label="Đối tượng" value={a.patientType} />
          <span className="ml-auto flex gap-2">
            <button type="button" className={TOGGLE} aria-expanded={adminOpen} onClick={() => setAdminOpen((o) => !o)}>
              {adminOpen ? "Thu gọn" : "Thông tin hành chính"}{adminOpen ? <ChevronUp className="h-4 w-4" aria-hidden="true" /> : <ChevronDown className="h-4 w-4" aria-hidden="true" />}
            </button>
            {onCollapse && <button type="button" className={TOGGLE} onClick={onCollapse}>Thu về một dòng</button>}
          </span>
        </div>
        {adminOpen && (
          <dl className="grid gap-x-6 gap-y-1 border-t pt-2 text-[13px] sm:grid-cols-2 lg:grid-cols-4">
            {a.more.map(([label, val]) => (
              <div key={label} className="min-w-0"><dt className="text-xs text-muted-foreground">{label}</dt><dd className="break-words font-medium">{val || "—"}</dd></div>
            ))}
          </dl>
        )}
      </div>
      {canViewClinical && <VitalsBox vitals={vitals} canEdit={canEditVitals} onHistory={onOpenVitalHistory} onImport={onOpenVitalImport} />}
    </div>
  );
}

function Info({ label, value, empty = "—" }: { label: string; value?: string | null; empty?: string }) {
  return <span><span className="text-muted-foreground">{label}</span> {value ? <b className="font-medium">{value}</b> : <span className="text-muted-foreground/60">{empty}</span>}</span>;
}

function VitalsBox({ vitals, canEdit, onHistory, onImport }: { vitals: InlineVitals; canEdit: boolean; onHistory: () => void; onImport: () => void }) {
  const v = vitals.merged.values;
  const hasOther = OTHER.some(([k]) => vitalText(v, k) !== "");
  // null = theo dữ liệu (có chỉ số thì tự mở); bấm nút thì theo người dùng
  const [choice, setChoice] = useState<boolean | null>(null);
  const open = choice ?? hasOther;
  return (
    <div className={cn(BOX, "px-3.5 py-2.5")} data-tour="enc-vital" data-testid="enc-vitals">
      <div className="mb-1 flex flex-wrap items-center gap-2">
        <span className="text-xs font-semibold text-primary">SINH HIỆU</span>
        {vitals.merged.recordCount > 0 && <button type="button" onClick={onHistory} data-testid="vital-history-link" className="inline-flex items-center gap-1 text-xs text-primary hover:underline"><History className="h-3.5 w-3.5" aria-hidden="true" />Lịch sử chỉnh sửa</button>}
        {canEdit && <button type="button" onClick={onImport} className="inline-flex items-center gap-1 text-xs text-primary hover:underline"><Upload className="h-3.5 w-3.5" aria-hidden="true" />Nhập từ InBody / ghi chú</button>}
        <button type="button" className={cn(TOGGLE, "ml-auto")} aria-expanded={open} onClick={() => setChoice(!open)}>
          {open ? "Thu gọn" : "Chỉ số khác"}{open ? <ChevronUp className="h-4 w-4" aria-hidden="true" /> : <ChevronDown className="h-4 w-4" aria-hidden="true" />}
        </button>
      </div>
      <div className="grid grid-cols-2 gap-1.5 sm:grid-cols-4 min-[90rem]:grid-cols-8">
        {MAIN.map(([k, label, unit]) => <VitalInput key={k} k={k} label={label} unit={unit} vitals={vitals} canEdit={canEdit} />)}
        <Box label="BMI (tự tính)" unit="kg/m²" muted>
          <span data-testid="vital-bmi" className={cn("text-sm text-primary", VIGA, vitalAbnormal(v, "bmi") && "text-[color:var(--status-critical)]")}>{bmiText(v) || "—"}</span>
        </Box>
        {open && OTHER.map(([k, label, unit]) => <VitalInput key={k} k={k} label={label} unit={unit} vitals={vitals} canEdit={canEdit} />)}
      </div>
    </div>
  );
}

function Box({ label, unit, muted, error, children }: { label: string; unit: string; muted?: boolean; error?: string; children: React.ReactNode }) {
  return (
    <div className="min-w-0">
      <p className="text-xs italic text-muted-foreground">{label}</p>
      <div className={cn("flex min-h-10 items-center gap-1 rounded-[10px] border px-1.5", muted && "bg-muted/60", error && "border-destructive")}>
        <div className="min-w-0 flex-1">{children}</div>
        <span className="shrink-0 text-[11px] text-muted-foreground">{unit}</span>
      </div>
      {error && <p className="text-[11px] text-destructive">{error}</p>}
    </div>
  );
}

function VitalInput({ k, label, unit, vitals, canEdit }: { k: InlineVitalKey; label: string; unit: string; vitals: InlineVitals; canEdit: boolean }) {
  const saved = vitalText(vitals.merged.values, k);
  return (
    <Box label={label} unit={unit} error={vitals.errors[k]}>
      <input
        aria-label={label}
        inputMode={k === "bp" ? "text" : "decimal"}
        disabled={!canEdit}
        value={vitals.drafts[k] ?? saved}
        placeholder={canEdit ? "" : "—"}
        onChange={(e) => vitals.setDraft(k, e.target.value)}
        onBlur={(e) => vitals.commit(k, e.target.value)}
        onKeyDown={(e) => { if (e.key === "Enter") e.currentTarget.blur(); }}
        className={cn("w-full min-w-12 bg-transparent text-sm text-primary outline-none disabled:cursor-default", VIGA, vitalAbnormal(vitals.merged.values, k) && "text-[color:var(--status-critical)]")}
      />
    </Box>
  );
}
