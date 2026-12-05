import type { Metadata } from "next";
import { BranchCatalogPanel } from "./_components/BranchCatalogPanel";
import { BranchPricingPageClient } from "./_components/BranchPricingPageClient";

export const metadata: Metadata = { title: "Danh mục và giá chi nhánh" };

export default function BranchPricingPage() {
  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-bold tracking-tight">Danh mục và giá chi nhánh</h2>
        <p className="text-sm text-muted-foreground">
          Mỗi chi nhánh có bản cấu hình danh mục riêng: giá chuẩn lấy từ danh mục pháp nhân, chi nhánh chỉ ghi đè giá và ẩn/hiện hàng
        </p>
      </div>
      <BranchCatalogPanel />
      <BranchPricingPageClient />
    </div>
  );
}
