import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { RequestListClient } from "./RequestListClient";

export const metadata: Metadata = { title: "Yêu cầu xin hàng" };

export default function StockRequestsPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Yêu cầu xin hàng" description="Chi nhánh xin hàng từ kho tổng; kho tổng xử lý bằng phiếu chuyển kho." />
      <RequestListClient />
    </div>
  );
}
