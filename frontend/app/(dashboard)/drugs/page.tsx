import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { DrugsPageClient } from "./_components/DrugsPageClient";

export const metadata: Metadata = { title: "Danh mục hàng hóa" };

export default function DrugsPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Danh mục hàng hóa" description="Thuốc, TPCN và vật tư y tế" />
      <DrugsPageClient />
    </div>
  );
}
