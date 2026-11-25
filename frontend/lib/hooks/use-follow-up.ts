"use client";

import { useEffect, useRef } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { getFollowUp } from "@/lib/api/follow-up";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";

export const followUpKey = (encounterId: string) => ["follow-up", encounterId] as const;

/** Hẹn tái khám của lượt khám; tự tải lại khi toa thuốc đã lưu thay đổi (số ngày lấy theo TG dùng). */
export function useFollowUp(encounterId: string, enabled = true) {
  const qc = useQueryClient();
  const { data: rx } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const signature = rx?.data.map((p) => `${p.id}:${p.status}:${p.items.map((i) => i.duration_days).join(",")}`).join("|");
  const last = useRef<string | undefined>(undefined);
  useEffect(() => {
    if (signature === undefined) return;
    if (last.current !== undefined && last.current !== signature) qc.invalidateQueries({ queryKey: followUpKey(encounterId) });
    last.current = signature;
  }, [signature, encounterId, qc]);
  return useQuery({ queryKey: followUpKey(encounterId), queryFn: () => getFollowUp(encounterId), enabled: enabled && !!encounterId });
}
