import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { StockTransfersPageClient } from "./_components/StockTransfersPageClient";

export const metadata: Metadata = { title: "Chuyển kho" };

export default function StockTransfersPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Chuyển kho"
        description="Kho tổng xuống chi nhánh, về kho tổng hoặc giữa hai chi nhánh. Kế toán duyệt trước khi hàng đi."
      />
      <StockTransfersPageClient />
    </div>
  );
}
