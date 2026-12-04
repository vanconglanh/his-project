"use client";

import { useQuery } from "@tanstack/react-query";
import { Badge } from "@/components/ui/badge";
import { getEncounterPaymentStatus } from "@/lib/api/billing";
import { formatCurrency } from "@/lib/utils/format";

/**
 * K-405: nhãn "Chưa thanh toán" ở bệnh án / lượt khám khi còn khoản chưa thu
 * (chưa lập hoá đơn, hoá đơn còn nợ, hoặc thuốc phát sau chưa vào hoá đơn).
 * Người không có quyền xem hoá đơn (403) thì không hiện gì.
 */
export function EncounterUnpaidBadge({ encounterId }: { encounterId: string }) {
  const { data } = useQuery({
    queryKey: ["billing", "payment-status", encounterId],
    queryFn: () => getEncounterPaymentStatus(encounterId),
    retry: false,
    staleTime: 30_000,
  });
  if (!data?.unpaid) return null;
  return (
    <Badge
      variant="outline"
      className="border-amber-300 bg-amber-50 text-amber-800"
      title={`Còn phải thu ${formatCurrency(data.outstanding)}`}
      data-testid="encounter-unpaid-badge"
    >
      Chưa thanh toán
    </Badge>
  );
}
