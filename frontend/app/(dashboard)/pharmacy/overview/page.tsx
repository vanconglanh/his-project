import { Suspense } from "react";
import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { KhoOverviewClient } from "./_components/KhoOverviewClient";

export const metadata: Metadata = { title: "Tổng quan kho" };

export default function KhoOverviewPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Tổng quan kho" description="Việc cần làm của bạn hôm nay." />
      <Suspense>
        <KhoOverviewClient />
      </Suspense>
    </div>
  );
}
