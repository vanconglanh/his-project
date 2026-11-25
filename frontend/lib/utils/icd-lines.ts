import type { Icd10Response } from "@/lib/api/types";

/** Ô chẩn đoán trong bệnh án lưu chữ, mỗi dòng một chẩn đoán "Tên bệnh (Mã ICD)" (bản in đọc cùng dạng). */
export function icdLines(value: unknown): string[] {
  return typeof value === "string" ? value.split("\n").map((l) => l.trim()).filter(Boolean) : [];
}

export function addIcdLine(value: unknown, item: Pick<Icd10Response, "code" | "name_vi">): string {
  const lines = icdLines(value);
  if (lines.some((l) => l.toUpperCase().endsWith(`(${item.code.toUpperCase()})`))) return lines.join("\n");
  return [...lines, `${item.name_vi} (${item.code})`].join("\n");
}

export function removeIcdLine(value: unknown, index: number): string {
  return icdLines(value).filter((_, i) => i !== index).join("\n");
}
