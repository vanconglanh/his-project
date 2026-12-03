import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { PoListClient } from "./PoListClient";

export const metadata: Metadata = { title: "Đơn đặt hàng (PO)" };

export default function PurchaseOrdersPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Đơn đặt hàng (PO)" description="PO chỉ dành cho kho tổng. Mọi PO phải được kế toán duyệt trước khi in gửi nhà cung cấp." />
      <PoListClient />
    </div>
  );
}
