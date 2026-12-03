import { Suspense } from "react";
import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { KhoReportsClient } from "./_components/KhoReportsClient";

export const metadata: Metadata = { title: "Báo cáo kho" };

export default function KhoReportsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Báo cáo kho"
        description="Mọi báo cáo lọc được theo từng kho và xem được tổng toàn hệ thống."
      />
      <Suspense>
        <KhoReportsClient />
      </Suspense>
    </div>
  );
}
