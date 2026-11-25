"use client";

import { useState } from "react";
import { X } from "lucide-react";
import { Icd10Picker } from "@/components/domain/Icd10Picker";
import type { Icd10Response } from "@/lib/api/types";
import type { IcdLine } from "@/lib/utils/emr-outpatient";

interface Props {
  inputId: string;
  lines: IcdLine[];
  onPick: (item: Icd10Response) => void;
  onRename: (index: number, name: string) => void;
  onRemove: (index: number) => void;
  readOnly: boolean;
  placeholder?: string;
  /** Đã đủ (vd chẩn đoán chính chỉ 1 dòng): chọn mã mới sẽ thay dòng cũ */
  invalid?: boolean;
}

/** Ô tìm ICD + các dòng "mã + chẩn đoán" sửa được tên; mã chỉ chọn từ danh mục. */
export function IcdRows({ inputId, lines, onPick, onRename, onRemove, readOnly, placeholder, invalid }: Props) {
  return (
    <div className="space-y-2" data-testid={`${inputId}-icd`}>
      {!readOnly && (
        <Icd10Picker compact inputId={inputId} placeholder={placeholder} invalid={invalid} onSelect={onPick} />
      )}
      {lines.map((l, i) => (
        <IcdRow key={`${i}-${l.code ?? "text"}`} line={l} readOnly={readOnly}
          onRename={(name) => onRename(i, name)} onRemove={() => onRemove(i)} />
      ))}
      {readOnly && lines.length === 0 && <p className="text-sm text-muted-foreground">Chưa có chẩn đoán</p>}
    </div>
  );
}

function IcdRow({ line, readOnly, onRename, onRemove }: { line: IcdLine; readOnly: boolean; onRename: (n: string) => void; onRemove: () => void }) {
  // Giữ chữ đang gõ (kể cả khoảng trắng cuối) trong lúc ô đang focus
  const [draft, setDraft] = useState<string | null>(null);
  return (
    <div className="flex min-h-10 items-center gap-2 rounded-[10px] border bg-card px-3 py-1">
      {line.code && (
        <span className="shrink-0 rounded-md bg-primary/10 px-2 py-0.5 text-[13px] text-primary [font-family:var(--font-viga)]">{line.code}</span>
      )}
      {line.code && !readOnly ? (
        <input
          aria-label={`Chẩn đoán ${line.code}`}
          className="min-w-0 flex-1 bg-transparent text-sm outline-none focus-visible:underline"
          value={draft ?? line.name}
          onChange={(e) => {
            setDraft(e.target.value);
            onRename(e.target.value);
          }}
          onBlur={() => setDraft(null)}
        />
      ) : (
        <span className="min-w-0 flex-1 break-words text-sm">{line.name}</span>
      )}
      {!readOnly && (
        <button type="button" onClick={onRemove} aria-label={`Bỏ chẩn đoán ${line.code ?? line.name}`}
          className="flex h-7 w-7 shrink-0 items-center justify-center rounded text-muted-foreground hover:text-destructive">
          <X className="h-4 w-4" aria-hidden="true" />
        </button>
      )}
    </div>
  );
}
