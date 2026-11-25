"use client";

import { useMemo } from "react";
import { useClsRounds } from "@/lib/hooks/use-cls-rounds";
import { useLabResults } from "@/lib/hooks/use-lab-results";
import { useRadResults } from "@/lib/hooks/use-rad-results";
import { clsBadges, type ClsBadge } from "@/lib/utils/emr-outpatient";

const DONE = /^(DONE|COMPLETED|RESULTED|VERIFIED|CANCEL)/i;

/** Chỉ định và kết quả CLS của lượt khám: dùng chung cho badge tab, tóm tắt bệnh án và cột trái. */
export function useEncounterCls(encounterId: string) {
  const { data: rounds } = useClsRounds(encounterId);
  const lab = useLabResults({ encounter_id: encounterId, page_size: 100 });
  const rad = useRadResults({ encounter_id: encounterId });

  return useMemo(() => {
    const active = (rounds?.rounds ?? []).filter((r) => r.status !== "CANCELLED");
    const orders = active.flatMap((r) => [...r.lab_orders, ...r.rad_orders]).filter((o) => !/^CANCEL/i.test(o.status));
    const pendingCount = active.reduce((n, r) => n + (r.progress?.pending ?? 0), 0);
    const loaded = lab.isSuccess && rad.isSuccess;
    const badges: ClsBadge[] = clsBadges(lab.data?.data ?? [], rad.data ?? []);
    return {
      orders,
      pending: { count: pendingCount, names: orders.filter((o) => !DONE.test(o.status)).map((o) => o.name).slice(0, 5) },
      badges,
      /** null khi chưa tải xong: không được ghép vào bệnh án */
      loadedBadges: loaded ? badges : null,
      resultIds: [...(lab.data?.data ?? []).map((r) => r.id), ...(rad.data ?? []).map((r) => r.id)],
    };
  }, [rounds, lab.isSuccess, lab.data, rad.isSuccess, rad.data]);
}
