import type { Metadata } from "next";
import { WarehouseConfigClient } from "./_components/WarehouseConfigClient";

export const metadata: Metadata = { title: "Cấu hình kho" };

export default function WarehouseConfigPage() {
  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-bold tracking-tight">Cấu hình kho</h2>
        <p className="text-sm text-muted-foreground">
          Mỗi pháp nhân một kho tổng và các kho chi nhánh. Nhập hàng chỉ vào kho tổng.
        </p>
      </div>
      <WarehouseConfigClient />
    </div>
  );
}
