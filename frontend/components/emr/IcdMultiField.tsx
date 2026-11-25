"use client";

import { X } from "lucide-react";
import { Icd10Picker } from "@/components/domain/Icd10Picker";
import { addIcdLine, icdLines, removeIcdLine } from "@/lib/utils/icd-lines";

interface Props {
  inputId: string;
  value: unknown;
  onChange: (value: string) => void;
  readOnly: boolean;
}

/** Chọn một hoặc nhiều chẩn đoán từ danh mục ICD-10, không gõ chữ tự do. Chữ cũ vẫn hiện, gỡ được. */
export function IcdMultiField({ inputId, value, onChange, readOnly }: Props) {
  const lines = icdLines(value);
  return (
    <div className="space-y-2" data-testid={`${inputId}-icd`}>
      {lines.length > 0 && (
        <ul className="space-y-1.5">
          {lines.map((line, i) => (
            <li key={`${i}-${line}`} className="flex items-center gap-2 rounded-md border px-3 py-1.5 text-sm">
              <span className="min-w-0 flex-1 break-words">{line}</span>
              {!readOnly && (
                <button
                  type="button"
                  onClick={() => onChange(removeIcdLine(value, i))}
                  aria-label={`Bỏ chẩn đoán ${line}`}
                  className="flex h-7 w-7 shrink-0 items-center justify-center rounded text-muted-foreground hover:text-destructive"
                >
                  <X className="h-4 w-4" aria-hidden="true" />
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      {readOnly
        ? lines.length === 0 && <p className="text-sm text-muted-foreground">Chưa có chẩn đoán</p>
        : <Icd10Picker compact inputId={inputId} onSelect={(item) => onChange(addIcdLine(value, item))} />}
    </div>
  );
}
