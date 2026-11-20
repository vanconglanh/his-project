"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { useEncounters, useOver12hAlerts } from "@/lib/hooks/use-encounters";
import { useBranches } from "@/lib/hooks/use-branches";
import { EncounterStatusBadge } from "@/components/domain/EncounterStatusBadge";
import { SimpleAvatar } from "@/components/domain/SimpleAvatar";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Skeleton } from "@/components/ui/skeleton";
import { PageHeader } from "@/components/ui/page-header";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { AlertTriangle, Stethoscope, Clock, RefreshCw, Plus, Users, MoreHorizontal, Activity, ClipboardList, CheckCircle, Search } from "lucide-react";
import { useDebounce } from "@/lib/hooks/use-debounce";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { useRooms } from "@/lib/hooks/use-reception";
import { useQuery } from "@tanstack/react-query";
import { listUsers } from "@/lib/api/users";
import { useAuthStore } from "@/lib/stores/auth-store";
import { isDoctorOnlyRole } from "@/lib/utils/roles";
import Link from "next/link";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import type { EncounterResponse } from "@/lib/api/types";
import { cn } from "@/lib/utils";
import { format, formatDistanceToNow } from "date-fns";
import { vi } from "date-fns/locale";

const ENCOUNTER_TYPE_LABELS: Record<string, string> = {
  FIRST_VISIT: "Khám mới",
  FOLLOW_UP: "Tái khám",
  EMERGENCY: "Cấp cứu",
  CONSULTATION: "Hội chẩn",
};

// HIS-002: hang 1 = tab trang thai (khong con bo loc trang thai trung lap), hang 2 = tim ten BN,
// hang 3 = Ngay (mac dinh hom nay) / Phong kham / Bac si (BS bi co dinh = chinh minh, enforce o BE).
type StatusTab = "WAITING" | "IN_PROGRESS" | "DONE" | "all";
const STATUS_TABS: { value: StatusTab; label: string }[] = [
  { value: "WAITING", label: "Chờ khám" },
  { value: "IN_PROGRESS", label: "Đang khám" },
  { value: "DONE", label: "Đã hoàn thành khám" },
  { value: "all", label: "Tất cả" },
];

export function EncountersPageClient() {
  const router = useRouter();
  const today = format(new Date(), "yyyy-MM-dd");
  const [tab, setTab] = useState<StatusTab>("WAITING");
  const [search, setSearch] = useState("");
  const debouncedSearch = useDebounce(search.trim(), 300);
  const [date, setDate] = useState(today);
  const [roomId, setRoomId] = useState("all");
  const [doctorId, setDoctorId] = useState("all");
  const [onlyOver12h, setOnlyOver12h] = useState(false);
  const [page, setPage] = useState(1);

  const { roles, isSuperAdmin, has } = usePermissions();
  const doctorOnly = isDoctorOnlyRole(roles, isSuperAdmin);
  const me = useAuthStore((s) => s.user);
  const { data: rooms } = useRooms();
  // BS khong co quyen user.read -> chi tai danh sach bac si khi la admin/quan ly.
  const { data: doctors } = useQuery({
    queryKey: ["users", { role: "bac_si", page_size: 100 }],
    queryFn: () => listUsers({ role: "bac_si", page_size: 100 }),
    enabled: !doctorOnly && has("user.read"),
    staleTime: 5 * 60_000,
  });

  // BM-07: tab "Chờ khám" hien THAT CA luot dang cho (khong gioi han ngay) - benh nhan check-in
  // tu hom truoc van dang cho khong duoc bi an.
  const applyDate = tab !== "WAITING" && !!date;
  const params = {
    ...(tab !== "all" && { status: tab }),
    ...(applyDate && { date_from: date, date_to: date }),
    ...(roomId !== "all" && { room_id: roomId }),
    // BS: backend tu gioi han theo chinh BS (bo qua doctor_id). Admin chon tu do.
    ...(!doctorOnly && doctorId !== "all" && { doctor_id: doctorId }),
    ...(debouncedSearch && { q: debouncedSearch }),
    page,
    page_size: 20,
  };

  const { data, isLoading, refetch } = useEncounters(params);
  const { data: alerts } = useOver12hAlerts();
  // BM-101: hàng đợi chờ khám (toàn bộ lượt WAITING, không phụ thuộc bộ lọc đang chọn)
  const [queueOpen, setQueueOpen] = useState(false);
  const { data: waitingData, isLoading: waitingLoading } = useEncounters({
    status: "WAITING",
    page: 1,
    page_size: 50,
  });
  const waitingList = waitingData?.data ?? [];
  const waitingCount = waitingData?.meta?.total ?? waitingList.length;

  const encounters = data?.data ?? [];
  const meta = data?.meta;
  const displayList = onlyOver12h ? encounters.filter((e) => e.alert_over_12h) : encounters;

  const roomItems: Record<string, string> = {
    all: "Tất cả phòng",
    ...Object.fromEntries((rooms ?? []).map((r) => [r.id, r.name])),
  };
  const doctorItems: Record<string, string> = doctorOnly
    ? { me: me?.fullName ?? "Bác sĩ hiện tại" }
    : {
        all: "Tất cả bác sĩ",
        ...Object.fromEntries((doctors?.data ?? []).map((d) => [d.id, d.full_name])),
      };

  function handleRowClick(id: string) {
    router.push(`/encounters/${id}`);
  }

  return (
    <div className="space-y-4">
      <PageHeader
        title="Khám bệnh"
        description="Quản lý lượt khám bệnh"
        actions={
          <>
            <Link href="/encounters/new">
              <Button size="sm" className="gap-2 min-h-[44px]">
                <Plus className="h-4 w-4" />
                Tạo lượt khám
              </Button>
            </Link>
            <Button
              size="sm"
              variant="outline"
              onClick={() => setQueueOpen(true)}
              className="gap-2 min-h-[44px]"
              aria-label={`Hàng đợi (${waitingCount})`}
            >
              <Users className="h-4 w-4" />
              Hàng đợi
              <Badge variant={waitingCount > 0 ? "destructive" : "secondary"} className="h-5 px-1 text-xs">
                {waitingCount}
              </Badge>
            </Button>
            <Button size="sm" variant="outline" onClick={() => refetch()} className="gap-2">
              <RefreshCw className="h-4 w-4" />
              Làm mới
            </Button>
          </>
        }
      />

      {/* Hàng 1: tab trạng thái */}
      <div role="tablist" aria-label="Trạng thái khám" className="flex flex-wrap gap-1 border-b" data-testid="encounter-status-tabs">
        {STATUS_TABS.map((t) => (
          <button
            key={t.value}
            role="tab"
            type="button"
            aria-selected={tab === t.value}
            onClick={() => { setTab(t.value); setPage(1); }}
            className={cn(
              "min-h-[44px] border-b-2 px-4 text-sm font-medium transition-colors",
              tab === t.value
                ? "border-primary text-primary"
                : "border-transparent text-muted-foreground hover:text-foreground"
            )}
          >
            {t.label}
            {t.value === "WAITING" && waitingCount > 0 && (
              <Badge variant="secondary" className="ml-2 h-5 px-1.5 text-xs">{waitingCount}</Badge>
            )}
          </button>
        ))}
      </div>

      {/* Hàng 2: tìm bệnh nhân */}
      <div className="relative max-w-xl">
        <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
        <Input
          value={search}
          onChange={(e) => { setSearch(e.target.value); setPage(1); }}
          placeholder="Tìm theo tên bệnh nhân..."
          className="min-h-[44px] pl-9"
          aria-label="Tìm tên bệnh nhân"
        />
      </div>

      {/* Hàng 3: bộ lọc */}
      <div className="flex flex-wrap items-end gap-3">
        <div className="space-y-1">
          <p className="text-xs text-muted-foreground">Ngày</p>
          <Input
            type="date"
            value={date}
            onChange={(e) => { setDate(e.target.value); setPage(1); }}
            className="w-44"
            aria-label="Ngày khám"
            disabled={tab === "WAITING"}
            title={tab === "WAITING" ? "Tab Chờ khám hiển thị tất cả lượt đang chờ" : undefined}
          />
        </div>
        <div className="space-y-1">
          <p className="text-xs text-muted-foreground">Phòng khám</p>
          <Select items={roomItems} value={roomId} onValueChange={(v) => { setRoomId(v ?? "all"); setPage(1); }}>
            <SelectTrigger className="w-52" aria-label="Phòng khám">
              <SelectValue placeholder="Phòng khám" />
            </SelectTrigger>
            <SelectContent>
              {Object.entries(roomItems).map(([v, l]) => (
                <SelectItem key={v} value={v}>{l}</SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
        <div className="space-y-1">
          <p className="text-xs text-muted-foreground">Bác sĩ</p>
          <Select
            items={doctorItems}
            value={doctorOnly ? "me" : doctorId}
            onValueChange={(v) => { if (!doctorOnly) { setDoctorId(v ?? "all"); setPage(1); } }}
            disabled={doctorOnly}
          >
            <SelectTrigger className="w-56" aria-label="Bác sĩ" data-testid="encounter-doctor-filter">
              <SelectValue placeholder="Bác sĩ" />
            </SelectTrigger>
            <SelectContent>
              {Object.entries(doctorItems).map(([v, l]) => (
                <SelectItem key={v} value={v}>{l}</SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
        <QuickFilterBtn
          active={onlyOver12h}
          onClick={() => setOnlyOver12h((v) => !v)}
          icon={<AlertTriangle className="h-4 w-4 text-red-500" />}
          danger
        >
          Quá 12h{alerts && alerts.length > 0 && (
            <Badge variant="destructive" className="ml-1 h-5 px-1 text-xs">{alerts.length}</Badge>
          )}
        </QuickFilterBtn>
        {(date !== today || roomId !== "all" || doctorId !== "all" || search || onlyOver12h) && (
          <Button
            variant="ghost"
            size="sm"
            onClick={() => {
              setDate(today);
              setRoomId("all");
              setDoctorId("all");
              setSearch("");
              setOnlyOver12h(false);
              setPage(1);
            }}
          >
            Đặt lại bộ lọc
          </Button>
        )}
      </div>
      {doctorOnly && (
        <p className="text-xs text-muted-foreground">
          Bạn đang xem lượt khám của chính mình và bệnh nhân đang chờ chưa phân bác sĩ.
        </p>
      )}
      {/* Table */}
      <div className="rounded-xl border overflow-x-auto">
        <table className="w-full text-sm">
          <thead>
            <tr className="border-b bg-muted/40">
              <th className="text-left px-4 py-2 font-medium">Bệnh nhân</th>
              <th className="text-left px-4 py-2 font-medium">Bác sĩ</th>
              <th className="text-left px-4 py-2 font-medium">Chi nhánh</th>
              <th className="text-left px-4 py-2 font-medium">Loại khám</th>
              <th className="text-left px-4 py-2 font-medium">Trạng thái</th>
              <th className="text-left px-4 py-2 font-medium">Bắt đầu</th>
              <th className="text-left px-4 py-2 font-medium">Cảnh báo</th>
              <th className="text-right px-4 py-2 font-medium"></th>
            </tr>
          </thead>
          <tbody className="divide-y">
            {isLoading ? (
              Array.from({ length: 6 }).map((_, i) => (
                <tr key={i}>
                  {Array.from({ length: 7 }).map((__, j) => (
                    <td key={j} className="px-4 py-2">
                      <Skeleton className="h-5 w-full" />
                    </td>
                  ))}
                </tr>
              ))
            ) : displayList.length === 0 ? (
              <tr>
                <td colSpan={8} className="py-12 text-center text-sm text-muted-foreground">
                  <Stethoscope className="mx-auto h-10 w-10 opacity-30 mb-2" />
                  Không có lượt khám nào
                </td>
              </tr>
            ) : (
              displayList.map((encounter) => (
                <EncounterRow
                  key={encounter.id}
                  encounter={encounter}
                  onClick={() => handleRowClick(encounter.id)}
                />
              ))
            )}
          </tbody>
        </table>
      </div>

      {/* Pagination */}
      {meta && meta.total > meta.page_size && (
        <div className="flex items-center justify-between">
          <p className="text-sm text-muted-foreground">
            Tổng {meta.total} lượt khám
          </p>
          <div className="flex gap-2">
            <Button
              variant="outline"
              size="sm"
              disabled={page <= 1}
              onClick={() => setPage((p) => p - 1)}
            >
              Trước
            </Button>
            <Button
              variant="outline"
              size="sm"
              disabled={page * meta.page_size >= meta.total}
              onClick={() => setPage((p) => p + 1)}
            >
              Sau
            </Button>
          </div>
        </div>
      )}

      <Sheet open={queueOpen} onOpenChange={setQueueOpen}>
        <SheetContent side="right" className="sm:max-w-md overflow-y-auto">
          <SheetHeader>
            <SheetTitle>Hàng đợi chờ khám ({waitingCount})</SheetTitle>
            <SheetDescription>Bệnh nhân đã tiếp đón, đang chờ bác sĩ khám</SheetDescription>
          </SheetHeader>
          <div className="space-y-2 px-4 pb-4">
            {waitingLoading ? (
              Array.from({ length: 4 }).map((_, i) => <Skeleton key={i} className="h-16 w-full" />)
            ) : waitingList.length === 0 ? (
              <div className="py-12 text-center text-sm text-muted-foreground">
                <Users className="mx-auto mb-2 h-10 w-10 opacity-30" />
                Không có bệnh nhân đang chờ khám
              </div>
            ) : (
              waitingList.map((e) => {
                const since = e.started_at ?? e.created_at;
                return (
                  <button
                    key={e.id}
                    type="button"
                    onClick={() => { setQueueOpen(false); router.push(`/encounters/${e.id}`); }}
                    className="w-full rounded-lg border p-3 text-left transition-colors hover:bg-accent/50 min-h-[44px]"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-medium">{e.patient_summary?.full_name ?? "—"}</span>
                      {e.alert_over_12h && (
                        <span className="flex items-center gap-1 text-xs font-medium text-red-600">
                          <AlertTriangle className="h-3.5 w-3.5" />
                          Quá 12h
                        </span>
                      )}
                    </div>
                    <p className="text-xs text-muted-foreground">
                      Phòng: {e.room_name ?? "—"} · Lý do: {e.reason_for_visit || "—"}
                    </p>
                    <p className="flex items-center gap-1 text-xs text-muted-foreground">
                      <Clock className="h-3 w-3" />
                      {since ? `Chờ ${formatDistanceToNow(new Date(since), { locale: vi })}` : "—"}
                    </p>
                  </button>
                );
              })
            )}
          </div>
        </SheetContent>
      </Sheet>
    </div>
  );
}

function EncounterRow({
  encounter,
  onClick,
}: {
  encounter: EncounterResponse;
  onClick: () => void;
}) {
  const router = useRouter();
  const isInProgress = encounter.status === "IN_PROGRESS";
  // BR-26: hiển thị chi nhánh của lượt khám, map từ danh sách chi nhánh đã cache
  const { data: branchData } = useBranches({ is_active: true });
  const branchName =
    encounter.branch_id != null
      ? branchData?.data?.find((b) => b.id === encounter.branch_id)?.name ?? `#${encounter.branch_id}`
      : "—";

  return (
    <tr
      className="hover:bg-accent/50 cursor-pointer transition-colors"
      onClick={onClick}
      tabIndex={0}
      onKeyDown={(e) => e.key === "Enter" && onClick()}
      role="row"
    >
      <td className="px-4 py-2">
        <div className="flex items-center gap-3">
          <SimpleAvatar name={encounter.patient_summary?.full_name ?? "?"} size="sm" />
          <div>
            <p className="font-medium">{encounter.patient_summary?.full_name ?? "—"}</p>
            {encounter.patient_summary?.year_of_birth && (
              <p className="text-xs text-muted-foreground">
                {encounter.patient_summary.year_of_birth} · {encounter.patient_summary.gender}
              </p>
            )}
          </div>
        </div>
      </td>
      <td className="px-4 py-2 text-muted-foreground">
        {encounter.doctor_name ?? "Chưa phân công"}
      </td>
      <td className="px-4 py-2 text-muted-foreground">{branchName}</td>
      <td className="px-4 py-2">
        <Badge variant="outline" className="text-xs">
          {ENCOUNTER_TYPE_LABELS[encounter.encounter_type] ?? encounter.encounter_type}
        </Badge>
      </td>
      <td className="px-4 py-2">
        <EncounterStatusBadge status={encounter.status} />
      </td>
      <td className="px-4 py-2 text-muted-foreground">
        {(() => {
          const s = encounter.started_at;
          return s ? format(new Date(s), "HH:mm, dd/MM", { locale: vi }) : "—";
        })()}
      </td>
      <td className="px-4 py-2">
        {encounter.alert_over_12h && (
          <div className="flex items-center gap-1 text-red-600">
            <AlertTriangle className="h-4 w-4" />
            <span className="text-xs font-medium">Quá 12h</span>
          </div>
        )}
      </td>
      <td className="px-4 py-2 text-right" onClick={(e) => e.stopPropagation()}>
        <div className="flex items-center justify-end gap-1">
          <Button
            variant="ghost"
            size="sm"
            className="text-xs h-8 hidden sm:inline-flex"
            onClick={() => router.push(`/encounters/${encounter.id}?tab=vitals`)}
            aria-label="Sinh hiệu"
          >
            <Activity className="mr-1 h-3.5 w-3.5" />
            Sinh hiệu
          </Button>
          <Button
            variant="ghost"
            size="sm"
            className="text-xs h-8 hidden sm:inline-flex"
            onClick={() => router.push(`/encounters/${encounter.id}?tab=diagnosis`)}
            aria-label="Chẩn đoán"
          >
            <ClipboardList className="mr-1 h-3.5 w-3.5" />
            Chẩn đoán
          </Button>
          {isInProgress && (
            <Button
              variant="ghost"
              size="sm"
              className="text-xs h-8 text-green-700 hidden sm:inline-flex"
              onClick={() => router.push(`/encounters/${encounter.id}?action=close`)}
              aria-label="Đóng lượt khám"
            >
              <CheckCircle className="mr-1 h-3.5 w-3.5" />
              Đóng
            </Button>
          )}
          <DropdownMenu>
            <DropdownMenuTrigger className="inline-flex h-8 w-8 items-center justify-center rounded-md hover:bg-muted" aria-label="Thao tác">
              <MoreHorizontal className="h-4 w-4" />
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuItem onClick={() => router.push(`/encounters/${encounter.id}`)}>
                <ClipboardList className="mr-2 h-4 w-4" />
                Xem chi tiết
              </DropdownMenuItem>
              <DropdownMenuSeparator />
              <DropdownMenuItem onClick={() => router.push(`/encounters/${encounter.id}?tab=vitals`)}>
                <Activity className="mr-2 h-4 w-4" />
                Sinh hiệu
              </DropdownMenuItem>
              <DropdownMenuItem onClick={() => router.push(`/encounters/${encounter.id}?tab=diagnosis`)}>
                <ClipboardList className="mr-2 h-4 w-4" />
                Chẩn đoán
              </DropdownMenuItem>
              {isInProgress && (
                <>
                  <DropdownMenuSeparator />
                  <DropdownMenuItem
                    onClick={() => router.push(`/encounters/${encounter.id}?action=close`)}
                    className="text-green-700"
                  >
                    <CheckCircle className="mr-2 h-4 w-4" />
                    Đóng lượt khám
                  </DropdownMenuItem>
                </>
              )}
            </DropdownMenuContent>
          </DropdownMenu>
        </div>
      </td>
    </tr>
  );
}

function QuickFilterBtn({
  children,
  active,
  onClick,
  icon,
  danger,
}: {
  children: React.ReactNode;
  active: boolean;
  onClick: () => void;
  icon?: React.ReactNode;
  danger?: boolean;
}) {
  return (
    <Button
      variant={active ? "default" : "outline"}
      size="sm"
      onClick={onClick}
      className={cn("gap-2", danger && !active && "border-red-300 text-red-600 hover:bg-red-50")}
    >
      {icon}
      {children}
    </Button>
  );
}
