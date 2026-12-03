import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { GrnListClient } from "./GrnListClient";

export const metadata: Metadata = { title: "Phiếu nhập kho (GRN)" };

export default function GrnListPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Phiếu nhập kho (GRN)" description="Phiếu nhập vào kho tổng, theo PO hoặc ngoài PO. Tồn chỉ tăng khi kế toán duyệt." />
      <GrnListClient />
    </div>
  );
}
