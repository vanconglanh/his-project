/** Tách lý do hủy "[HUY:...]" (backend ghép vào note khi hủy đơn) khỏi ghi chú gốc để hiển thị thân thiện. */
export function splitCancelNote(note?: string | null): { note: string; cancelReason: string | null } {
  if (!note) return { note: "", cancelReason: null };
  const reasons: string[] = [];
  const clean = note.replace(/\s*\[HUY:([^\]]*)\]/g, (_m, r: string) => {
    if (r.trim()) reasons.push(r.trim());
    return "";
  });
  return { note: clean.trim(), cancelReason: reasons.length ? reasons.join("; ") : null };
}
