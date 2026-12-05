import type { Metadata } from "next";
import { LegalEntityOverviewClient } from "./_components/LegalEntityOverviewClient";

export const metadata: Metadata = { title: "Tổng quan pháp nhân" };

export default function LegalEntityOverviewPage() {
  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-bold tracking-tight">Tổng quan pháp nhân</h2>
        <p className="text-sm text-muted-foreground">
          Xem và duyệt xuyên chi nhánh. Màn hình chỉ đọc, không có thao tác ghi.
        </p>
      </div>
      <LegalEntityOverviewClient />
    </div>
  );
}
