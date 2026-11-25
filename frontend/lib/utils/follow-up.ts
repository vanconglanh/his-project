import type { EmrFormValues } from "@/lib/api/types";
import type { FollowUp } from "@/lib/api/follow-up";

/** Dòng tái khám hệ thống đã ghi vào ô Hướng điều trị (để biết bác sĩ đã sửa hay chưa). */
export const FOLLOW_UP_LINE_KEY = "tai_kham_tu_ghi";
const FIELD = "huong_dieu_tri_tiep_theo";
const WEEKDAYS = ["Chủ Nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy"];

export const weekdayVn = (iso: string) => WEEKDAYS[new Date(`${iso}T00:00:00Z`).getUTCDay()] ?? "";
export const dateVn = (iso: string) => iso.split("-").reverse().join("/");

export function followUpLine(f: Pick<FollowUp, "follow_up_date" | "content">): string {
  const content = (f.content ?? "").split("\n").map((s) => s.trim()).filter(Boolean).join("; ");
  return `Tái khám ngày ${dateVn(f.follow_up_date)} (${weekdayVn(f.follow_up_date)})${content ? `: ${content}` : ""}`;
}

/** Ghi dòng tái khám vào đầu ô Hướng điều trị. Bác sĩ đã sửa dòng này thì giữ nguyên. Không đổi gì thì trả null. */
export function withFollowUpLine(values: EmrFormValues, f: FollowUp | undefined): EmrFormValues | null {
  if (!f?.saved) return null;
  const old = typeof values[FOLLOW_UP_LINE_KEY] === "string" ? (values[FOLLOW_UP_LINE_KEY] as string) : "";
  const text = typeof values[FIELD] === "string" ? (values[FIELD] as string) : "";
  const next = f.is_enabled ? followUpLine(f) : "";
  if (next === old) return null;
  const lines = text ? text.split("\n") : [];
  const at = old ? lines.indexOf(old) : -1;
  if (old && at < 0) return null;
  const rest = at >= 0 ? lines.filter((_, i) => i !== at) : lines;
  const pos = Math.max(at, 0);
  const merged = next ? [...rest.slice(0, pos), next, ...rest.slice(pos)] : rest;
  return { ...values, [FIELD]: merged.join("\n"), [FOLLOW_UP_LINE_KEY]: next };
}
