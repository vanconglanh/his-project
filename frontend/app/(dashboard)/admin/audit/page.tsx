"use client";

import { useState } from "react";
import { Search } from "lucide-react";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { HisStatusBadge, type HisStatusVariant } from "@/components/ui/status-badge";
import { DataTable, type Column } from "@/components/ui/DataTable";
import { PageHeader } from "@/components/ui/page-header";
import { useAuditLogs } from "@/lib/hooks/use-roles";
import { Tabs, TabsList, TabsTrigger, TabsContent } from "@/components/ui/tabs";
import { CHANGE_TYPE_LABELS } from "@/lib/api/branch-staff";
import { useAdminChangeLogs, usePatientAccessLogs } from "@/lib/hooks/use-branch-staff";
import type { AdminChangeLog, PatientAccessLog } from "@/lib/api/branch-staff";
import type { AuditLogResponse, AuditAction } from "@/lib/api/types";
import { formatDateTime } from "@/lib/utils/format";

const ACTION_VARIANTS: Record<AuditAction, HisStatusVariant> = {
  CREATE: "done",
  UPDATE: "progress",
  DELETE: "critical",
  LOGIN: "waiting",
  LOGOUT: "waiting",
  EXPORT: "insurance",
  SIGN: "warning",
  VIEW: "waiting",
  CONFIRM: "waiting",
};

const ACTION_LABELS: Record<AuditAction, string> = {
  CREATE: "Tạo mới",
  UPDATE: "Cập nhật",
  DELETE: "Xoá",
  LOGIN: "Đăng nhập",
  LOGOUT: "Đăng xuất",
  EXPORT: "Xuất file",
  SIGN: "Ký xác nhận",
  VIEW: "Xem",
  CONFIRM: "Xác nhận",
};

function SystemAuditTab() {
  const [page, setPage] = useState(1);
  const [actionFilter, setActionFilter] = useState("ALL");
  const [resourceFilter, setResourceFilter] = useState("");
  const [selectedLog, setSelectedLog] = useState<AuditLogResponse | null>(null);

  const params = {
    page,
    page_size: 20,
    action: actionFilter !== "ALL" ? actionFilter : undefined,
    resource_type: resourceFilter || undefined,
    sort: "-created_at",
  };

  const { data, isLoading } = useAuditLogs(params);

  const columns: Column<AuditLogResponse>[] = [
    {
      key: "created_at",
      header: "Thời gian",
      cell: (row) => (
        <span className="text-sm whitespace-nowrap">{formatDateTime(row.created_at)}</span>
      ),
    },
    {
      key: "user",
      header: "Người dùng",
      cell: (row) => (
        <span className="text-sm">{row.user_email ?? <span className="text-muted-foreground">—</span>}</span>
      ),
    },
    {
      key: "action",
      header: "Hành động",
      cell: (row) => (
        <HisStatusBadge variant={ACTION_VARIANTS[row.action] ?? "waiting"}>
          {ACTION_LABELS[row.action] ?? row.action}
        </HisStatusBadge>
      ),
    },
    {
      key: "resource",
      header: "Đối tượng",
      cell: (row) => (
        <div>
          <span className="text-sm">{row.resource_type ?? "—"}</span>
          {row.resource_id && (
            <p className="text-xs text-muted-foreground font-mono">{row.resource_id.slice(0, 8)}...</p>
          )}
        </div>
      ),
    },
    {
      key: "ip",
      header: "IP",
      cell: (row) => (
        <span className="text-sm font-mono">{row.ip_address ?? "—"}</span>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <p className="text-sm text-muted-foreground">Theo dõi mọi thao tác trên hệ thống</p>

      <div className="flex gap-3 flex-wrap">
        <div className="relative flex-1 min-w-[200px]">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
          <Input
            placeholder="Lọc theo loại đối tượng..."
            value={resourceFilter}
            onChange={(e) => { setResourceFilter(e.target.value); setPage(1); }}
            className="pl-9"
          />
        </div>
        <Select
          items={{ ALL: "Tất cả hành động", ...ACTION_LABELS }}
          value={actionFilter}
          onValueChange={(v) => { if (v) { setActionFilter(v); setPage(1); } }}
        >
          <SelectTrigger className="w-44">
            <SelectValue placeholder="Hành động" />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="ALL">Tất cả hành động</SelectItem>
            <SelectItem value="CREATE">Tạo mới</SelectItem>
            <SelectItem value="UPDATE">Cập nhật</SelectItem>
            <SelectItem value="DELETE">Xoá</SelectItem>
            <SelectItem value="LOGIN">Đăng nhập</SelectItem>
            <SelectItem value="LOGOUT">Đăng xuất</SelectItem>
            <SelectItem value="EXPORT">Xuất file</SelectItem>
            <SelectItem value="SIGN">Ký xác nhận</SelectItem>
            <SelectItem value="VIEW">Xem</SelectItem>
            <SelectItem value="CONFIRM">Xác nhận</SelectItem>
          </SelectContent>
        </Select>
      </div>

      <DataTable
        columns={columns}
        data={data?.data ?? []}
        isLoading={isLoading}
        meta={data?.meta}
        onPageChange={setPage}
        onRowClick={(row) => setSelectedLog(row)}
        onRowDoubleClick={(row) => setSelectedLog(row)}
      />

      {/* Detail sheet */}
      <Sheet open={!!selectedLog} onOpenChange={(o) => !o && setSelectedLog(null)}>
        <SheetContent className="w-full sm:max-w-xl overflow-y-auto px-6 pb-6">
          <SheetHeader>
            <SheetTitle>Chi tiết nhật ký</SheetTitle>
          </SheetHeader>
          {selectedLog && (
            <div className="mt-4 space-y-3 text-sm">
              <div className="grid grid-cols-[120px_1fr] gap-2 border-b pb-2">
                <span className="text-muted-foreground">Thời gian</span>
                <span>{formatDateTime(selectedLog.created_at)}</span>
              </div>
              <div className="grid grid-cols-[120px_1fr] gap-2 border-b pb-2">
                <span className="text-muted-foreground">Người dùng</span>
                <span>{selectedLog.user_email ?? "—"}</span>
              </div>
              <div className="grid grid-cols-[120px_1fr] gap-2 border-b pb-2">
                <span className="text-muted-foreground">Hành động</span>
                <HisStatusBadge variant={ACTION_VARIANTS[selectedLog.action] ?? "waiting"}>
                  {ACTION_LABELS[selectedLog.action] ?? selectedLog.action}
                </HisStatusBadge>
              </div>
              <div className="grid grid-cols-[120px_1fr] gap-2 border-b pb-2">
                <span className="text-muted-foreground">Đối tượng</span>
                <span>{selectedLog.resource_type ?? "—"}</span>
              </div>
              <div className="grid grid-cols-[120px_1fr] gap-2 border-b pb-2">
                <span className="text-muted-foreground">ID đối tượng</span>
                <span className="font-mono text-xs">{selectedLog.resource_id ?? "—"}</span>
              </div>
              <div className="grid grid-cols-[120px_1fr] gap-2 border-b pb-2">
                <span className="text-muted-foreground">IP</span>
                <span className="font-mono">{selectedLog.ip_address ?? "—"}</span>
              </div>
              <div>
                <p className="text-muted-foreground mb-2">Chi tiết thay đổi</p>
                <pre className="bg-muted rounded p-3 text-xs overflow-auto max-h-64 whitespace-pre-wrap">
                  {selectedLog.details
                    ? JSON.stringify(selectedLog.details, null, 2)
                    : "Không có chi tiết"}
                </pre>
              </div>
            </div>
          )}
        </SheetContent>
      </Sheet>
    </div>
  );
}

const changeColumns: Column<AdminChangeLog>[] = [
  { key: "changed_at", header: "Thời gian", cell: (r) => <span className="text-sm whitespace-nowrap">{formatDateTime(r.changed_at)}</span> },
  { key: "actor", header: "Người thực hiện", cell: (r) => <span className="text-sm">{r.actor_name ?? "—"}</span> },
  { key: "type", header: "Loại", cell: (r) => <span className="text-sm">{CHANGE_TYPE_LABELS[r.change_type] ?? r.change_type}</span> },
  { key: "object", header: "Đối tượng", cell: (r) => <span className="text-sm">{r.object_label ?? "—"}</span> },
  {
    key: "values",
    header: "Giá trị cũ → mới",
    cell: (r) => <span className="text-sm">{r.old_value ?? "Chưa có"} → {r.new_value ?? "—"}</span>,
  },
];

const accessColumns: Column<PatientAccessLog>[] = [
  { key: "accessed_at", header: "Thời gian", cell: (r) => <span className="text-sm whitespace-nowrap">{formatDateTime(r.accessed_at)}</span> },
  { key: "viewer", header: "Người xem", cell: (r) => <span className="text-sm">{r.viewer_name ?? "—"}</span> },
  { key: "action", header: "Thao tác", cell: (r) => <span className="text-sm">{r.action}</span> },
  { key: "patient", header: "Hồ sơ bệnh nhân", cell: (r) => <span className="text-sm">{r.patient_label ?? "—"}</span> },
  { key: "scope", header: "Phạm vi", cell: (r) => <span className="text-sm">{r.scope_note ?? "—"}</span> },
];

function ChangeLogTab() {
  const [page, setPage] = useState(1);
  const { data, isLoading } = useAdminChangeLogs({ page, page_size: 20 });
  return (
    <div className="space-y-3">
      <h2 className="text-lg font-semibold">Nhật ký thay đổi</h2>
      <p className="text-sm text-muted-foreground">
        Mọi thay đổi gán quyền, cấu hình, giá và trạng thái chi nhánh: ai, lúc nào, giá trị cũ và mới.
      </p>
      <p className="text-xs text-muted-foreground">
        Nhật ký chỉ đọc, không sửa và không xoá. Quản lý hệ thống cấp pháp nhân thấy mọi chi nhánh; Quản trị viên chi nhánh chỉ thấy dòng của chi nhánh mình.
      </p>
      <DataTable columns={changeColumns} data={data?.data ?? []} isLoading={isLoading} meta={data?.meta} onPageChange={setPage} />
    </div>
  );
}

function PatientAccessTab() {
  const [page, setPage] = useState(1);
  const { data, isLoading } = usePatientAccessLogs({ page, page_size: 20 });
  return (
    <div className="space-y-3">
      <h2 className="text-lg font-semibold">Nhật ký truy cập hồ sơ</h2>
      <p className="text-sm text-muted-foreground">
        Mỗi lần nhân sự xem lượt khám của chi nhánh khác đều được ghi lại (đặc tả chi nhánh mục 3 quy tắc 11).
      </p>
      <p className="text-xs text-muted-foreground">
        Không ghi mật khẩu hay dữ liệu y khoa chi tiết vào nhật ký; chỉ ghi ai xem hồ sơ nào, lúc nào.
      </p>
      <DataTable columns={accessColumns} data={data?.data ?? []} isLoading={isLoading} meta={data?.meta} onPageChange={setPage} />
    </div>
  );
}

export default function AuditPage() {
  // Figma 01.9 (741-626 / 741-689): trang "Nhật ký" mặc định mở nhật ký thay đổi cấu hình và gán quyền.
  return (
    <div className="space-y-4">
      <PageHeader title="Nhật ký" description="Nhật ký thay đổi, truy cập hồ sơ bệnh nhân và thao tác hệ thống" />
      <Tabs defaultValue="changes" className="space-y-4">
        <TabsList>
          <TabsTrigger value="changes">Thay đổi cấu hình và gán quyền</TabsTrigger>
          <TabsTrigger value="access">Truy cập hồ sơ bệnh nhân</TabsTrigger>
          <TabsTrigger value="system">Nhật ký thao tác hệ thống</TabsTrigger>
        </TabsList>
        <TabsContent value="changes"><ChangeLogTab /></TabsContent>
        <TabsContent value="access"><PatientAccessTab /></TabsContent>
        <TabsContent value="system"><SystemAuditTab /></TabsContent>
      </Tabs>
    </div>
  );
}
