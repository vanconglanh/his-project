"use client";

import { useState } from "react";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogFooter,
  DialogDescription,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { AlertTriangle, ShieldCheck } from "lucide-react";

interface Props {
  open: boolean;
  onClose: () => void;
  onSign: (signatureData: string, certificateId: string) => void;
  isLoading?: boolean;
  /** Cảnh báo không chặn ký, vd còn đơn thuốc nháp */
  warning?: string;
}

export function EmrSignDialog({ open, onClose, onSign, isLoading, warning }: Props) {
  const [pin, setPin] = useState("");

  function handleSign() {
    // Mock: in dev, use PIN as signature_data, "DEV_CERT" as cert id
    const mockSig = btoa(`MOCK_PKCS7_${pin}_${Date.now()}`);
    onSign(mockSig, "DEV_CERT_SLOT_1");
    setPin("");
  }

  return (
    <Dialog open={open} onOpenChange={(v) => !v && onClose()}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <ShieldCheck className="h-5 w-5 text-primary" />
            Ký số bệnh án điện tử
          </DialogTitle>
          <DialogDescription>
            Nhập PIN USB token để ký số bệnh án. Sau khi ký, bệnh án không thể sửa.
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-4 py-2">
          {warning && (
            <p role="alert" data-testid="emr-sign-warning" className="flex items-start gap-2 rounded-md border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-200">
              <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
              {warning}
            </p>
          )}
          <div className="space-y-1.5">
            <Label htmlFor="pin-input">PIN USB Token</Label>
            <Input
              id="pin-input"
              type="password"
              placeholder="Nhập PIN..."
              value={pin}
              onChange={(e) => setPin(e.target.value)}
              onKeyDown={(e) => e.key === "Enter" && pin && handleSign()}
              autoFocus
            />
          </div>
          <p className="text-xs text-muted-foreground">
            Môi trường dev: nhập bất kỳ PIN để mô phỏng ký số.
          </p>
        </div>
        <DialogFooter>
          <Button variant="outline" onClick={onClose} disabled={isLoading}>
            Huỷ
          </Button>
          <Button onClick={handleSign} disabled={!pin || isLoading}>
            {isLoading ? "Đang ký..." : "Ký số"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
