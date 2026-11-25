"use client";

import { useEffect, useState } from "react";
import { toast } from "sonner";
import { saveAllEncounterDrafts, useEncounterHasUnsaved } from "@/lib/stores/encounter-draft-store";
import {
  Save,
  CheckCircle,
  ChevronDown,
  Loader2,
  PauseCircle,
  Play,
  Printer,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { EncounterStatusBadge } from "@/components/domain/EncounterStatusBadge";
import { HisStatusBadge } from "@/components/ui/status-badge";
import { RoomTransferSelect } from "@/components/domain/RoomTransferSelect";
import type { EncounterStatus } from "@/lib/api/types";

export interface EncounterToolbarProps {
  /** HIS-006: dung cho nut "Lưu" chung (luu moi tab dang co thay doi) */
  encounterId?: string;
  status: EncounterStatus;
  patientName: string;
  roomId?: string | null;
  roomName?: string | null;
  /** Vé tiếp đón đang ở trạng thái chờ kết quả CLS */
  isWaitingCls: boolean;
  /** Có tìm được vé tiếp đón tương ứng không (cần cho chuyển phòng / chờ CLS) */
  hasTicket: boolean;
  canEdit: boolean;
  isPending?: boolean;
  onStart: () => void;
  onWaitForCls: () => void;
  onResume: () => void;
  /** Mở hộp thoại kiểm tra + ký số + kết thúc */
  onFinish: () => void;
  onTransferRoom: (roomId: string) => void;
  onPrintEncounter: () => void;
  /** Chỉ bệnh án đã lưu bằng mẫu Bệnh án ngoại trú mới in được. */
  canPrintEncounter?: boolean;
  onPrintCls: () => void;
  onPrintRx: () => void;
}

/** HIS-006: canh bao roi trang khi con du lieu chua luu (gan o thanh hanh dong, luon co tren man kham). */
function useUnsavedGuard(encounterId: string) {
  const hasUnsaved = useEncounterHasUnsaved(encounterId);
  useEffect(() => {
    if (!hasUnsaved) return;
    const handler = (e: BeforeUnloadEvent) => {
      e.preventDefault();
      e.returnValue = "";
    };
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [hasUnsaved]);
}

/** HIS-006: nut "Lưu" chung, nam trong noi dung tab luu thu cong. */
export function EncounterSaveAllButton({ encounterId, canEdit }: { encounterId: string; canEdit: boolean }) {
  const hasUnsaved = useEncounterHasUnsaved(encounterId);
  const [saving, setSaving] = useState(false);

  async function handleSave() {
    setSaving(true);
    try {
      const { saved, failed } = await saveAllEncounterDrafts(encounterId);
      if (failed.length > 0) toast.error(`Chưa lưu được: ${failed.join(", ")}. Vui lòng kiểm tra lại.`);
      else if (saved.length > 0) toast.success(`Đã lưu: ${saved.join(", ")}`);
      else toast.info("Không có thay đổi cần lưu");
    } finally {
      setSaving(false);
    }
  }

  return (
    <Button
      variant={hasUnsaved ? "default" : "outline"}
      className="min-h-[44px] gap-2"
      onClick={handleSave}
      disabled={!canEdit || saving}
      data-testid="encounter-save-all"
      title={hasUnsaved ? "Có thay đổi chưa lưu" : "Lưu hồ sơ khám"}
    >
      {saving ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> : <Save className="h-4 w-4" aria-hidden="true" />}
      Lưu
      {hasUnsaved && !saving && <span className="h-2 w-2 rounded-full bg-amber-400" aria-label="Có thay đổi chưa lưu" />}
    </Button>
  );
}

export function EncounterToolbar({
  encounterId,
  status,
  patientName,
  roomId,
  roomName,
  isWaitingCls,
  hasTicket,
  canEdit,
  isPending,
  onStart,
  onWaitForCls,
  onResume,
  onFinish,
  onTransferRoom,
  onPrintEncounter,
  canPrintEncounter = true,
  onPrintCls,
  onPrintRx,
}: EncounterToolbarProps) {
  useUnsavedGuard(encounterId ?? "");
  const isWaiting = status === "WAITING";
  const isInProgress = status === "IN_PROGRESS";

  return (
    <div className="sticky -top-4 z-20 -mx-4 flex min-h-[61px] flex-wrap items-center gap-2 border-b border-border bg-card/95 px-4 py-2 backdrop-blur md:-top-6 md:-mx-6 md:px-6">
      {isWaitingCls ? (
        <HisStatusBadge variant="waiting">Chờ kết quả CLS</HisStatusBadge>
      ) : (
        <EncounterStatusBadge status={status} />
      )}

      {(isWaiting || isInProgress) && (
        <RoomTransferSelect
          patientName={patientName}
          currentRoomId={roomId}
          currentRoomName={roomName}
          disabled={!hasTicket || isPending}
          isPending={isPending}
          onTransfer={(id) => onTransferRoom(id)}
        />
      )}

      <div className="ml-auto flex flex-wrap items-center gap-2">
        {isWaiting && (
          <Button
            className="min-h-[44px] gap-2"
            onClick={onStart}
            disabled={isPending}
            data-tour="enc-start"
          >
            {isPending ? (
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
            ) : (
              <Play className="h-4 w-4" aria-hidden="true" />
            )}
            Bắt đầu khám
          </Button>
        )}

        {isInProgress && !isWaitingCls && (
          <Button
            variant="outline"
            className="min-h-[44px] gap-2"
            onClick={onWaitForCls}
            disabled={!hasTicket || isPending}
            title="Tạm dừng ca khám, gọi bệnh nhân tiếp theo"
          >
            <PauseCircle className="h-4 w-4" aria-hidden="true" />
            Chờ kết quả CLS
          </Button>
        )}

        {isWaitingCls && (
          <Button
            variant="outline"
            className="min-h-[44px] gap-2"
            onClick={onResume}
            disabled={!hasTicket || isPending}
          >
            <Play className="h-4 w-4" aria-hidden="true" />
            Tiếp tục khám
          </Button>
        )}

        <DropdownMenu>
          <DropdownMenuTrigger
            render={<Button variant="outline" className="min-h-[44px] gap-2" aria-label="In tài liệu" />}
          >
            <Printer className="h-4 w-4" aria-hidden="true" />
            In
            <ChevronDown className="h-4 w-4" aria-hidden="true" />
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end">
            <DropdownMenuItem onClick={onPrintEncounter} disabled={!canPrintEncounter}>
              {canPrintEncounter ? "In bệnh án ngoại trú" : "In bệnh án (cần mẫu Bệnh án ngoại trú đã ký số)"}
            </DropdownMenuItem>
            <DropdownMenuItem onClick={onPrintCls}>In phiếu chỉ định</DropdownMenuItem>
            <DropdownMenuItem onClick={onPrintRx}>In đơn thuốc</DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>

        {isInProgress && (
          <Button
            className="min-h-[44px] gap-2"
            onClick={onFinish}
            disabled={!canEdit || isPending}
            data-tour="enc-finish"
          >
            {isPending ? (
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
            ) : (
              <CheckCircle className="h-4 w-4" aria-hidden="true" />
            )}
            Kết thúc khám
          </Button>
        )}
      </div>

    </div>
  );
}
