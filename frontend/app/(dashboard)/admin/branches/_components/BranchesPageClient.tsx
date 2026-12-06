"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { useBranches, useDeleteBranch, useSetDefaultBranch, branchKeys } from "@/lib/hooks/use-branches";
import { updateBranch, type BranchResponse } from "@/lib/api/branches";
import type { LifecycleAction } from "@/lib/api/branch-admin";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { ConfirmDialog } from "@/components/domain/ConfirmDialog";
import { BranchCloneDialog } from "@/components/domain/BranchCloneDialog";
import { BranchReadinessDialog } from "@/components/domain/BranchReadinessDialog";
import { BranchLifecycleDialog } from "@/components/domain/BranchLifecycleDialog";
import { Search, Plus, Star, Copy, ListChecks, Trash2 } from "lucide-react";
import { cn } from "@/lib/utils";
import { matchesSearch } from "@/lib/utils/search-text";

/** Vòng đời Figma 01.2: Chuẩn bị → Đang hoạt động → Tạm ngưng → Đã đóng */
const STATUS_CONFIG: Record<string, { label: string; className: string }> = {
  DRAFT: { label: "Chuẩn bị", className: "bg-gray-100 text-gray-700 border-gray-300" },
  CONFIGURING: { label: "Chuẩn bị", className: "bg-gray-100 text-gray-700 border-gray-300" },
  READY_CHECK: { label: "Chuẩn bị", className: "bg-gray-100 text-gray-700 border-gray-300" },
  ACTIVE: { label: "Đang hoạt động", className: "bg-green-100 text-green-800 border-green-300" },
  SUSPENDED: { label: "Tạm ngưng", className: "bg-amber-100 text-amber-800 border-amber-300" },
  CLOSED: { label: "Đã đóng", className: "bg-red-100 text-red-800 border-red-300" },
};

function StatusBadge({ status }: { status: string }) {
  const cfg = STATUS_CONFIG[status] ?? { label: status, className: "bg-gray-100 text-gray-700 border-gray-300" };
  return (
    <Badge variant="outline" className={cfg.className}>
      {cfg.label}
    </Badge>
  );
}

interface DetailPanelProps {
  branch: BranchResponse;
  onClose: () => void;
  onLifecycle: (a: LifecycleAction) => void;
  onClone: () => void;
  onReadiness: () => void;
  onDelete: () => void;
  onSetDefault: () => void;
  onEditFull: () => void;
}

function BranchDetailPanel({ branch, onClose, onLifecycle, onClone, onReadiness, onDelete, onSetDefault, onEditFull }: DetailPanelProps) {
  const qc = useQueryClient();
  const [name, setName] = useState(branch.name);
  const [shortName, setShortName] = useState(branch.short_name ?? "");
  const [address, setAddress] = useState(branch.address ?? "");
  const [phone, setPhone] = useState(branch.phone ?? "");

  useEffect(() => {
    setName(branch.name);
    setShortName(branch.short_name ?? "");
    setAddress(branch.address ?? "");
    setPhone(branch.phone ?? "");
  }, [branch]);

  const save = useMutation({
    mutationFn: () =>
      updateBranch(branch.id, {
        code: branch.code,
        name: name.trim(),
        short_name: shortName.trim(),
        address: address.trim(),
        phone: phone.trim(),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: branchKeys.all });
      toast.success("Đã lưu chi nhánh");
    },
    onError: () => toast.error("Lưu chi nhánh thất bại"),
  });

  const isActive = branch.status === "ACTIVE";
  const isSuspended = branch.status === "SUSPENDED";
  const isClosed = branch.status === "CLOSED";

  return (
    <aside className="space-y-4 rounded-lg border bg-card p-4" aria-label="Chi tiết chi nhánh">
      <div className="flex items-center justify-between">
        <h3 className="text-sm font-semibold">
          {branch.code} · {branch.name}
        </h3>
        <StatusBadge status={branch.status} />
      </div>

      <div className="space-y-3">
        <div className="space-y-1">
          <Label>Mã chi nhánh</Label>
          <Input value={branch.code} readOnly disabled />
          <p className="text-xs text-muted-foreground">Không đổi sau khi đã có dữ liệu.</p>
        </div>
        <div className="space-y-1">
          <Label htmlFor="bp-name">Tên chi nhánh</Label>
          <Input id="bp-name" value={name} onChange={(e) => setName(e.target.value)} disabled={isClosed} />
        </div>
        <div className="space-y-1">
          <Label htmlFor="bp-short">Tên ngắn</Label>
          <Input id="bp-short" value={shortName} onChange={(e) => setShortName(e.target.value)} disabled={isClosed} />
        </div>
        <div className="space-y-1">
          <Label>Pháp nhân</Label>
          <Input value={`${branch.legal_entity_name ?? "—"} (chỉ đọc)`} readOnly disabled />
        </div>
        <div className="space-y-1">
          <Label>Kho chi nhánh</Label>
          <Input
            value={branch.warehouse_code ? `${branch.warehouse_code} · tự tạo cùng chi nhánh` : "Chưa có kho"}
            readOnly
            disabled
          />
        </div>
        <div className="space-y-1">
          <Label htmlFor="bp-address">Địa chỉ</Label>
          <Input id="bp-address" value={address} onChange={(e) => setAddress(e.target.value)} disabled={isClosed} />
        </div>
        <div className="space-y-1">
          <Label htmlFor="bp-phone">Số điện thoại</Label>
          <Input id="bp-phone" value={phone} onChange={(e) => setPhone(e.target.value)} disabled={isClosed} />
        </div>
        <div className="space-y-1">
          <Label>Trạng thái</Label>
          <div>
            <StatusBadge status={branch.status} />
          </div>
        </div>
      </div>

      {isClosed && (
        <p className="rounded-md bg-red-50 p-2 text-xs text-red-800">Chi nhánh đã đóng, không mở lại được.</p>
      )}

      <div className="flex flex-wrap gap-2">
        {isActive && (
          <>
            <Button variant="outline" size="sm" onClick={() => onLifecycle("suspend")}>
              Tạm ngưng
            </Button>
            <Button variant="destructive" size="sm" onClick={() => onLifecycle("close")}>
              Đóng chi nhánh
            </Button>
          </>
        )}
        {isSuspended && (
          <>
            <Button variant="outline" size="sm" onClick={() => onLifecycle("reopen")}>
              Mở lại
            </Button>
            <Button variant="destructive" size="sm" onClick={() => onLifecycle("close")}>
              Đóng chi nhánh
            </Button>
          </>
        )}
      </div>

      <div className="flex justify-end gap-2 border-t pt-3">
        <Button variant="outline" size="sm" onClick={onClose}>
          Hủy
        </Button>
        <Button size="sm" onClick={() => save.mutate()} disabled={save.isPending || isClosed || !name.trim()}>
          {save.isPending ? "Đang lưu..." : "Lưu"}
        </Button>
      </div>

      <div className="flex flex-wrap gap-1 border-t pt-3">
        <Button variant="ghost" size="sm" onClick={onEditFull}>
          Sửa đầy đủ
        </Button>
        <Button variant="ghost" size="sm" onClick={onClone}>
          <Copy className="mr-1 h-4 w-4" /> Nhân bản
        </Button>
        <Button variant="ghost" size="sm" onClick={onReadiness}>
          <ListChecks className="mr-1 h-4 w-4" /> Checklist go-live
        </Button>
        {!branch.is_default && !isClosed && (
          <Button variant="ghost" size="sm" onClick={onSetDefault}>
            <Star className="mr-1 h-4 w-4" /> Đặt mặc định
          </Button>
        )}
        <Button variant="ghost" size="sm" className="text-destructive" onClick={onDelete}>
          <Trash2 className="mr-1 h-4 w-4" /> Xóa
        </Button>
      </div>
    </aside>
  );
}

export function BranchesPageClient() {
  const router = useRouter();
  const [q, setQ] = useState("");
  const [legalFilter, setLegalFilter] = useState<string>("");
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [deleteBranch, setDeleteBranch] = useState<BranchResponse | null>(null);
  const [cloneOpen, setCloneOpen] = useState(false);
  const [readinessBranch, setReadinessBranch] = useState<BranchResponse | null>(null);
  const [lifecycle, setLifecycle] = useState<LifecycleAction | null>(null);

  const { data, isLoading } = useBranches();
  const deleteMutation = useDeleteBranch();
  const setDefaultMutation = useSetDefaultBranch();

  const all = data?.data ?? [];
  const legalEntities = Array.from(
    new Map(all.filter((b) => b.legal_entity_id != null).map((b) => [b.legal_entity_id as number, b.legal_entity_name ?? `#${b.legal_entity_id}`])).entries(),
  );
  const branches = all
    .filter((b) => matchesSearch(`${b.name} ${b.short_name ?? ""} ${b.code}`, q))
    .filter((b) => (legalFilter ? String(b.legal_entity_id ?? "") === legalFilter : true));
  const selected = all.find((b) => b.id === selectedId) ?? null;

  return (
    <div className="space-y-4">
      <div className="flex items-center gap-2">
        <div className="relative max-w-sm flex-1">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            data-tour="branch-search"
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder="Tìm chi nhánh..."
            className="pl-9"
          />
        </div>
        {legalEntities.length > 1 && (
          <select
            aria-label="Lọc theo pháp nhân"
            value={legalFilter}
            onChange={(e) => setLegalFilter(e.target.value)}
            className="h-9 rounded-md border bg-background px-2 text-sm"
          >
            <option value="">Tất cả pháp nhân</option>
            {legalEntities.map(([id, name]) => (
              <option key={id} value={String(id)}>{name}</option>
            ))}
          </select>
        )}
        <Button data-tour="branch-create" size="sm" onClick={() => router.push("/admin/branches/new")}>
          <Plus className="mr-2 h-4 w-4" />
          Tạo chi nhánh
        </Button>
      </div>

      {legalEntities.length === 1 && (
        <p className="text-sm text-muted-foreground">Chi nhánh thuộc pháp nhân {legalEntities[0][1]}</p>
      )}

      <div className={cn("grid gap-4", selected ? "lg:grid-cols-[1fr_380px]" : "grid-cols-1")}>
        <div className="space-y-2" data-tour="branch-table">
          {isLoading ? (
            Array.from({ length: 5 }).map((_, i) => <Skeleton key={i} className="h-12 w-full" />)
          ) : (
            <div className="overflow-x-auto rounded-lg border">
              <table className="w-full text-sm">
                <thead className="bg-muted/50 text-left text-xs text-muted-foreground">
                  <tr>
                    <th className="p-2">Mã</th>
                    <th className="p-2">Tên chi nhánh</th>
                    <th className="p-2">Pháp nhân</th>
                    <th className="p-2">Kho chi nhánh</th>
                    <th className="p-2">Nhân sự</th>
                    <th className="p-2">Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {branches.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="p-8 text-center text-muted-foreground">
                        {all.length > 0
                          ? "Không tìm thấy chi nhánh phù hợp với từ khoá hoặc bộ lọc."
                          : 'Chưa có chi nhánh nào. Bấm "Tạo chi nhánh" để thêm mới.'}
                      </td>
                    </tr>
                  ) : (
                    branches.map((b) => (
                      <tr
                        key={b.id}
                        onClick={() => setSelectedId(b.id)}
                        onDoubleClick={() => router.push(`/admin/branches/${b.id}/edit`)}
                        className={cn("cursor-pointer border-t hover:bg-muted/40", b.id === selectedId && "bg-muted/60")}
                      >
                        <td className="p-2 font-mono text-xs">{b.code}</td>
                        <td className="p-2">
                          <span className="font-medium">{b.name}</span>
                          {b.is_default && (
                            <Badge variant="outline" className="ml-1.5 gap-0.5 border-amber-300 bg-amber-50 text-[10px] text-amber-700">
                              <Star className="h-3 w-3" /> Mặc định
                            </Badge>
                          )}
                        </td>
                        <td className="p-2 text-xs">{b.legal_entity_name ?? "—"}</td>
                        <td className="p-2 font-mono text-xs">{b.warehouse_code ?? "—"}</td>
                        <td className="p-2">{b.user_count ?? 0}</td>
                        <td className="p-2">
                          <StatusBadge status={b.status} />
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          )}
          <p className="text-xs text-muted-foreground">
            Trạng thái: Chuẩn bị → Đang hoạt động → Tạm ngưng → Đã đóng. Không xoá dữ liệu chi nhánh; chi nhánh đã đóng
            không mở lại được.
          </p>
        </div>

        {selected && (
          <BranchDetailPanel
            branch={selected}
            onClose={() => setSelectedId(null)}
            onLifecycle={setLifecycle}
            onClone={() => setCloneOpen(true)}
            onReadiness={() => setReadinessBranch(selected)}
            onDelete={() => setDeleteBranch(selected)}
            onSetDefault={() => setDefaultMutation.mutate(selected.id)}
            onEditFull={() => router.push(`/admin/branches/${selected.id}/edit`)}
          />
        )}
      </div>

      <ConfirmDialog
        open={!!deleteBranch}
        onOpenChange={(o) => !o && setDeleteBranch(null)}
        title="Xóa chi nhánh"
        description={`Bạn có chắc muốn xóa chi nhánh "${deleteBranch?.name}"?`}
        variant="destructive"
        confirmLabel="Xóa"
        isLoading={deleteMutation.isPending}
        onConfirm={async () => {
          if (!deleteBranch) return;
          await deleteMutation.mutateAsync(deleteBranch.id);
          setDeleteBranch(null);
          setSelectedId(null);
        }}
      />

      <BranchCloneDialog
        open={cloneOpen}
        onOpenChange={setCloneOpen}
        branches={branches}
        defaultSourceId={selected?.id}
      />

      <BranchReadinessDialog
        open={!!readinessBranch}
        onOpenChange={(o) => !o && setReadinessBranch(null)}
        branch={readinessBranch}
      />

      <BranchLifecycleDialog
        open={lifecycle !== null}
        onOpenChange={(o) => !o && setLifecycle(null)}
        branch={selected}
        action={lifecycle ?? "suspend"}
      />
    </div>
  );
}
