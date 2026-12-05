import type { Metadata } from "next";
import { LegalEntitiesClient } from "./_components/LegalEntitiesClient";

export const metadata: Metadata = { title: "Cấu hình pháp nhân" };

export default function LegalEntitiesPage() {
  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-bold tracking-tight">Cấu hình pháp nhân</h2>
        <p className="text-sm text-muted-foreground">
          Hệ thống → Pháp nhân → Chi nhánh → Kho. Hoá đơn và xuất BHYT dùng tên, MST, địa chỉ của pháp nhân;
          mã CSKCB ưu tiên của chi nhánh. Mỗi pháp nhân có một kho tổng.
        </p>
      </div>
      <LegalEntitiesClient />
    </div>
  );
}
