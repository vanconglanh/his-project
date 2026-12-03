"use client";

import { Suspense } from "react";
import { useSearchParams } from "next/navigation";
import { Skeleton } from "@/components/ui/skeleton";
import { GrnEditor } from "@/components/domain/kho/GrnEditor";

function NewGrnContent() {
  const poId = useSearchParams().get("poId");
  // Có poId -> GRN theo PO (tự điền dòng còn lại); không có -> Ngoài PO, bắt buộc lý do. Kho nhập luôn là kho tổng.
  return <GrnEditor id={null} poId={poId} />;
}

export default function NewGrnPage() {
  return (
    <Suspense fallback={<Skeleton className="h-96 w-full" />}>
      <NewGrnContent />
    </Suspense>
  );
}
