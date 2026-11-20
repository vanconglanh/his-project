"use client";

import { useState } from "react";
import Link from "next/link";
import { toast } from "sonner";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Skeleton } from "@/components/ui/skeleton";
import { Separator } from "@/components/ui/separator";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import {
  ChevronLeft,
  CreditCard,
  FileText,
  Printer,
  CheckCircle,
  XCircle,
  ShieldCheck,
  QrCode,
} from "lucide-react";
import { useBilling, useFinalizeBilling, useVoidBilling, useApplyBhyt, useApplyVoucher, useAdjustExamFee } from "@/lib/hooks/use-billing";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Stethoscope, Pencil } from "lucide-react";
import { usePayments } from "@/lib/hooks/use-payments";
import { useEInvoices } from "@/lib/hooks/use-einvoice";
import { BillingStatusBadge } from "@/components/domain/BillingStatusBadge";
import { PaymentDialog } from "@/components/domain/PaymentDialog";
import { EInvoiceIssueDialog } from "@/components/domain/EInvoiceIssueDialog";
import { ConfirmDialog } from "@/components/domain/ConfirmDialog";
import { DynamicQrPaymentDialog } from "@/components/domain/DynamicQrPaymentDialog";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { formatCurrency } from "@/lib/utils/format";
import { printBillingPdf } from "@/lib/api/billing";
import { downloadEInvoiceXml as downloadXml } from "@/lib/api/einvoice";
import { format } from "date-fns";
import { cn } from "@/lib/utils";
import { GroupDiscountCard, LineDiscountDialog, lineDiscount } from "@/components/domain/BillingDiscountControls";
import type { BillingItem } from "@/lib/api/billing";

interface Props {
  id: string;
}

export function BillingDetailClient({ id }: Props) {
  const [payOpen, setPayOpen] = useState(false);
  const [qrOpen, setQrOpen] = useState(false);
  const [einvoiceOpen, setEinvoiceOpen] = useState(false);
  const [voidOpen, setVoidOpen] = useState(false);
  const [voidReason, setVoidReason] = useState("");
  const [bhytOpen, setBhytOpen] = useState(false);

  const { data: billing, isLoading } = useBilling(id);
  const { data: paymentsData } = usePayments({ billing_id: id });
  const { data: einvoiceData } = useEInvoices({ billing_id: id });

  const finalize = useFinalizeBilling();
  const voidBilling = useVoidBilling();
  const applyBhyt = useApplyBhyt();
  const applyVoucher = useApplyVoucher();
  const adjustExamFee = useAdjustExamFee();
  const [voucherCode, setVoucherCode] = useState("");
  const [examAdjustOpen, setExamAdjustOpen] = useState(false);
  const [examUnitPrice, setExamUnitPrice] = useState("");
  const [examDiscount, setExamDiscount] = useState("");
  const [examReason, setExamReason] = useState("");
  const { has } = usePermissions();
  // HIS-014: thu ngan giam gia / mien phi tung dong (khac dong phi kham da co dialog rieng).
  const [discountItem, setDiscountItem] = useState<BillingItem | null>(null);

  const payments = paymentsData?.data ?? [];
  const einvoice = einvoiceData?.data?.[0];

  async function handleFinalize() {
    try {
      await finalize.mutateAsync(id);
      toast.success("Đã xác nhận hoá đơn");
    } catch (err: unknown) {
      // BM-37 (Lark Bug-Feedback): truoc day catch khong doc ma loi tra ve tu BE, luon hien
      // toast chung "Khong the xac nhan hoa don" du that su la 1 trong 3 ly do khac nhau, khien
      // Le tan khong biet phai lam gi tiep theo. Map dung ma loi + goi y hanh dong can lam.
      const code = (err as { response?: { data?: { error?: { code?: string } } } })?.response?.data
        ?.error?.code;
      switch (code) {
        case "BILLING_ALREADY_FINALIZED":
          toast.error("Hoá đơn này đã được xác nhận trước đó");
          break;
        case "BILLING_VOID":
          toast.error("Hoá đơn đã bị huỷ, không thể xác nhận. Vui lòng tạo hoá đơn mới nếu cần");
          break;
        case "BILLING_NOT_FOUND":
          toast.error("Không tìm thấy hoá đơn, vui lòng tải lại trang");
          break;
        case "PERMISSION_DENIED":
          // BM-37: vai tro khong co quyen billing.finalize (vd Le tan) -> 403 PERMISSION_DENIED.
          // Truoc day loi nay roi vao default im lang -> nguoi dung khong biet ly do.
          toast.error("Bạn không có quyền xác nhận hoá đơn. Vui lòng chuyển cho Kế toán/Thu ngân.");
          break;
        default:
          toast.error("Xác nhận hoá đơn thất bại, vui lòng thử lại hoặc liên hệ kỹ thuật");
      }
    }
  }

  async function handleApplyVoucher() {
    const code = voucherCode.trim();
    if (!code) return;
    try {
      await applyVoucher.mutateAsync({ id, code });
      toast.success("Đã áp mã voucher");
      setVoucherCode("");
    } catch (err: unknown) {
      const c = (err as { response?: { data?: { error?: { code?: string } } } })?.response?.data?.error?.code;
      const map: Record<string, string> = {
        VOUCHER_NOT_FOUND: "Không tìm thấy mã voucher",
        VOUCHER_EXPIRED: "Mã voucher đã hết hạn hoặc chưa đến ngày hiệu lực",
        VOUCHER_USAGE_EXCEEDED: "Mã voucher đã hết lượt sử dụng",
        VOUCHER_INACTIVE: "Mã voucher đang ngừng hoạt động",
        VOUCHER_ALREADY_APPLIED: "Hoá đơn này đã áp mã voucher",
        VOUCHER_NOT_APPLICABLE: "Mã voucher không áp dụng được cho các mục trong hoá đơn",
        PERMISSION_DENIED: "Bạn không có quyền áp mã voucher",
      };
      toast.error((c && map[c]) || "Áp mã voucher thất bại, vui lòng thử lại");
    }
  }

  function openExamAdjust(item: { unit_price: number; discount_percent: number; adjust_reason?: string | null }) {
    setExamUnitPrice(String(item.unit_price ?? 0));
    setExamDiscount(String(item.discount_percent ?? 0));
    setExamReason(item.adjust_reason ?? "");
    setExamAdjustOpen(true);
  }

  async function handleSubmitExamAdjust() {
    const reason = examReason.trim();
    if (!reason) {
      toast.error("Vui lòng nhập lý do điều chỉnh phí khám");
      return;
    }
    try {
      await adjustExamFee.mutateAsync({
        id,
        body: {
          unit_price: examUnitPrice === "" ? null : Number(examUnitPrice),
          discount_percent: examDiscount === "" ? null : Number(examDiscount),
          reason,
        },
      });
      toast.success("Đã điều chỉnh phí khám");
      setExamAdjustOpen(false);
    } catch (err: unknown) {
      const c = (err as { response?: { data?: { error?: { code?: string } } } })?.response?.data?.error?.code;
      const map: Record<string, string> = {
        EXAM_FEE_REASON_REQUIRED: "Vui lòng nhập lý do điều chỉnh",
        EXAM_FEE_NOT_FOUND: "Hoá đơn không có dòng phí khám",
        BILLING_ALREADY_FINALIZED: "Chỉ điều chỉnh khi hoá đơn còn nháp",
        PERMISSION_DENIED: "Bạn không có quyền điều chỉnh phí khám",
      };
      toast.error((c && map[c]) || "Điều chỉnh phí khám thất bại, vui lòng thử lại");
    }
  }

  async function handleVoid(reason: string) {
    try {
      await voidBilling.mutateAsync({ id, reason });
      toast.success("Đã huỷ hoá đơn");
    } catch {
      toast.error("Không thể huỷ hoá đơn");
    }
  }

  if (isLoading) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-8 w-64" />
        <Skeleton className="h-48 w-full" />
        <Skeleton className="h-48 w-full" />
      </div>
    );
  }

  if (!billing) {
    return (
      <div className="flex h-64 items-center justify-center text-muted-foreground">
        Không tìm thấy hoá đơn
      </div>
    );
  }

  // BM-63: an nut thao tac khi vai tro thieu quyen tuong ung (vd Le tan khong co billing.finalize /
  // payment.collect / billing.void) -> tranh hien nut roi bam bi 403. Permission codes lay tu
  // diab_his_sec_permissions + [RequirePermission] trong BillingsController/PaymentsController.
  const canPay = (billing.status === "FINALIZED" || billing.status === "PARTIAL_PAID") && billing.balance > 0 && has("payment.collect");
  const canFinalize = billing.status === "DRAFT" && has("billing.finalize");
  const canVoid = billing.status !== "VOID" && billing.status !== "PAID" && has("billing.void");
  const einvoiceIssued = einvoice?.status === "ISSUED";

  return (
    <div className="space-y-6">
      <LineDiscountDialog billingId={id} item={discountItem} onClose={() => setDiscountItem(null)} />
      {/* Back + header */}
      <div className="flex items-start justify-between gap-4">
        <div className="flex items-center gap-3">
          <Link href="/cashier" className="inline-flex h-8 w-8 items-center justify-center rounded-lg hover:bg-muted">
            <ChevronLeft className="h-5 w-5" />
          </Link>
          <div>
            <div className="flex items-center gap-2">
              <h2 className="text-xl font-bold">{billing.bill_no}</h2>
              <BillingStatusBadge status={billing.status} />
            </div>
            <p className="text-sm text-muted-foreground">
              {billing.patient_summary?.full_name} — {format(new Date(billing.created_at), "dd/MM/yyyy HH:mm")}
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {canFinalize && (
            <Button data-tour="bill-confirm" variant="outline" size="sm" onClick={handleFinalize} disabled={finalize.isPending}>
              <CheckCircle className="mr-2 h-4 w-4" />
              Xác nhận hoá đơn
            </Button>
          )}
          {canPay && (
            <Button data-tour="bill-pay" size="sm" onClick={() => setPayOpen(true)}>
              <CreditCard className="mr-2 h-4 w-4" />
              Thu tiền
            </Button>
          )}
          {canPay && (
            <Button data-tour="bill-qr" variant="outline" size="sm" onClick={() => setQrOpen(true)}>
              <QrCode className="mr-2 h-4 w-4" />
              Thanh toán QR
            </Button>
          )}
          <Button variant="outline" size="sm" onClick={() => printBillingPdf(id)}>
            <Printer className="mr-2 h-4 w-4" />
            In hoá đơn
          </Button>
          {canVoid && (
            <Button variant="outline" size="sm" className="text-destructive border-destructive hover:bg-destructive/10" onClick={() => setVoidOpen(true)}>
              <XCircle className="mr-2 h-4 w-4" />
              Huỷ hoá đơn
            </Button>
          )}
        </div>
      </div>

      <div className="grid gap-6 lg:grid-cols-3">
        {/* Left: items + summary */}
        <div className="space-y-6 lg:col-span-2">
          {/* Items table */}
          <Card data-tour="bill-items">
            <CardHeader>
              <CardTitle className="text-base">Mục hoá đơn</CardTitle>
            </CardHeader>
            <CardContent className="p-0">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>Nội dung</TableHead>
                    <TableHead className="text-right">SL</TableHead>
                    <TableHead className="text-right">Đơn giá</TableHead>
                    <TableHead className="text-right">VAT</TableHead>
                    <TableHead className="text-right">Giảm</TableHead>
                    <TableHead className="text-right">Thành tiền</TableHead>
                    <TableHead>BHYT</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {billing.items.map((item) => (
                    <TableRow key={item.id}>
                      <TableCell>
                        <div>
                          <div className="flex items-center gap-2">
                            <p className="font-medium text-sm">{item.name}</p>
                            {item.is_exam_fee && (
                              <Badge variant="outline" className="gap-1 text-xs bg-emerald-50 text-emerald-700 border-emerald-200">
                                <Stethoscope className="h-3 w-3" /> Phí khám
                              </Badge>
                            )}
                            {item.is_exam_fee && item.covered_by_subscription_id && (
                              <Badge variant="outline" className="text-xs bg-violet-50 text-violet-700 border-violet-200">
                                Trong gói
                              </Badge>
                            )}
                          </div>
                          {item.code && <p className="text-xs text-muted-foreground">{item.code}</p>}
                          {item.adjust_reason && (item.is_exam_fee || lineDiscount(item) > 0) && (
                            <p className="text-xs text-amber-600">
                              {item.line_total === 0 && lineDiscount(item) > 0 ? "Miễn phí" : "Đã điều chỉnh"}: {item.adjust_reason}
                            </p>
                          )}
                        </div>
                      </TableCell>
                      <TableCell className="text-right">{item.quantity}</TableCell>
                      <TableCell className="text-right">{formatCurrency(item.unit_price)}</TableCell>
                      <TableCell className="text-right">{item.vat_rate}%</TableCell>
                      <TableCell className="text-right text-green-700">
                        {lineDiscount(item) > 0 ? `-${formatCurrency(lineDiscount(item))}` : "—"}
                      </TableCell>
                      <TableCell className="text-right font-medium">{formatCurrency(item.line_total)}</TableCell>
                      <TableCell>
                        <div className="flex items-center gap-2">
                          {item.bhyt_applicable && (
                            <Badge variant="outline" className="text-xs bg-blue-50 text-blue-700 border-blue-200">
                              BHYT
                            </Badge>
                          )}
                          {item.is_exam_fee && billing.status === "DRAFT" && has("billing.update") && (
                            <Button
                              variant="ghost"
                              size="sm"
                              className="h-7 gap-1 px-2 text-xs"
                              onClick={() => openExamAdjust(item)}
                            >
                              <Pencil className="h-3 w-3" /> Điều chỉnh
                            </Button>
                          )}
                          {!item.is_exam_fee && billing.status === "DRAFT" && has("billing.discount") && (
                            <Button
                              variant="ghost"
                              size="sm"
                              className="h-7 gap-1 px-2 text-xs"
                              onClick={() => setDiscountItem(item)}
                              data-testid="line-discount-btn"
                            >
                              <Pencil className="h-3 w-3" /> Giảm / Miễn
                            </Button>
                          )}
                        </div>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </CardContent>
          </Card>

          {/* Payments */}
          <Card>
            <CardHeader>
              <CardTitle className="text-base">Lịch sử thanh toán</CardTitle>
            </CardHeader>
            <CardContent>
              {payments.length === 0 ? (
                <p className="text-sm text-muted-foreground">Chưa có thanh toán</p>
              ) : (
                <div className="space-y-2">
                  {payments.map((p) => (
                    <div key={p.id} className="flex items-center justify-between rounded-lg bg-muted/30 px-3 py-2 text-sm">
                      <div>
                        <span className="font-medium">{p.method.replace("QR_", "")}</span>
                        {p.reference && <span className="ml-2 text-muted-foreground text-xs">#{p.reference}</span>}
                      </div>
                      <div className="flex items-center gap-3">
                        <span>{p.paid_at ? format(new Date(p.paid_at), "dd/MM HH:mm") : "—"}</span>
                        <span className="font-semibold text-green-600">{formatCurrency(p.amount)}</span>
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </CardContent>
          </Card>
        </div>

        {/* Right: summary + BHYT + eInvoice */}
        <div className="space-y-4">
          {billing.status === "DRAFT" && has("billing.discount") && (
            <GroupDiscountCard billingId={id} items={billing.items} />
          )}
          {/* Summary */}
          <Card data-tour="bill-summary">
            <CardHeader>
              <CardTitle className="text-base">Tổng hợp</CardTitle>
            </CardHeader>
            <CardContent className="space-y-2 text-sm">
              {billing.items.some((it) => lineDiscount(it) > 0) && (
                <SummaryRow
                  label="Đã giảm trên các dòng"
                  value={`-${formatCurrency(billing.items.reduce((s, it) => s + lineDiscount(it), 0))}`}
                  className="text-green-600"
                />
              )}
              <SummaryRow label="Tạm tính" value={formatCurrency(billing.subtotal)} />
              <SummaryRow label="VAT" value={formatCurrency(billing.vat_total)} />
              {billing.discount_amount > 0 && (
                <SummaryRow label="Giảm giá" value={`-${formatCurrency(billing.discount_amount)}`} className="text-green-600" />
              )}
              {billing.bhyt_amount > 0 && (
                <SummaryRow label="BHYT thanh toán" value={`-${formatCurrency(billing.bhyt_amount)}`} className="text-blue-600" />
              )}
              <Separator />
              <SummaryRow label="Bệnh nhân phải trả" value={formatCurrency(billing.patient_payable)} className="font-bold text-base" />
              <SummaryRow label="Đã thu" value={formatCurrency(billing.paid_amount)} className="text-green-600" />
              <SummaryRow
                label="Còn lại"
                value={formatCurrency(billing.balance)}
                className={billing.balance > 0 ? "font-bold text-destructive" : "text-muted-foreground"}
              />
            </CardContent>
          </Card>

          {/* BHYT */}
          {(billing.payer === "BHYT" || billing.payer === "MIXED") && billing.bhyt_amount === 0 && (
            <Card>
              <CardContent className="pt-4">
                <Button
                  data-tour="bill-bhyt"
                  variant="outline"
                  className="w-full border-blue-300 text-blue-700 hover:bg-blue-50"
                  onClick={() => setBhytOpen(true)}
                >
                  <ShieldCheck className="mr-2 h-4 w-4" />
                  Áp dụng BHYT
                </Button>
              </CardContent>
            </Card>
          )}

          {/* BM-95: Voucher — chỉ áp được khi hoá đơn còn DRAFT */}
          {billing.status === "DRAFT" && has("billing.update") && (
            <Card>
              <CardHeader className="pb-2">
                <CardTitle className="text-sm">Mã voucher</CardTitle>
              </CardHeader>
              <CardContent>
                <form
                  className="flex gap-2"
                  onSubmit={(e) => {
                    e.preventDefault();
                    void handleApplyVoucher();
                  }}
                >
                  <Input
                    value={voucherCode}
                    onChange={(e) => setVoucherCode(e.target.value.toUpperCase())}
                    placeholder="Nhập mã voucher"
                    aria-label="Mã voucher"
                    className="h-11 uppercase"
                  />
                  <Button
                    type="submit"
                    variant="outline"
                    className="h-11"
                    disabled={applyVoucher.isPending || !voucherCode.trim()}
                  >
                    Áp dụng
                  </Button>
                </form>
              </CardContent>
            </Card>
          )}

          {/* eInvoice */}
          <Card>
            <CardHeader>
              <CardTitle className="text-base">Hoá đơn điện tử</CardTitle>
            </CardHeader>
            <CardContent>
              {einvoice ? (
                <div className="space-y-2 text-sm">
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">Số HĐ:</span>
                    <span className="font-mono font-semibold">{einvoice.invoice_no}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">Mã CQT:</span>
                    <span className="font-mono text-xs">{einvoice.cqt_code}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">Nhà cung cấp:</span>
                    <Badge variant="outline">{einvoice.provider}</Badge>
                  </div>
                  <div className="flex gap-2 mt-3">
                    {einvoice.pdf_url && (
                      <a
                        href={einvoice.pdf_url}
                        target="_blank"
                        rel="noopener noreferrer"
                        className="inline-flex flex-1 items-center justify-center gap-1 rounded-lg border border-border px-2.5 py-1 text-[0.8rem] font-medium hover:bg-muted"
                      >
                        <FileText className="h-4 w-4" /> PDF
                      </a>
                    )}
                    <Button size="sm" variant="outline" className="flex-1" onClick={() => downloadXml(einvoice.id)}>
                      <FileText className="mr-1 h-4 w-4" /> XML
                    </Button>
                  </div>
                </div>
              ) : (
                <Button
                  variant="outline"
                  className="w-full"
                  onClick={() => setEinvoiceOpen(true)}
                  disabled={billing.status !== "PAID" && billing.status !== "FINALIZED"}
                >
                  <FileText className="mr-2 h-4 w-4" />
                  Phát hành HĐĐT
                </Button>
              )}
            </CardContent>
          </Card>
        </div>
      </div>

      {/* Dialogs */}
      <PaymentDialog
        open={payOpen}
        onOpenChange={setPayOpen}
        billingId={id}
        balance={billing.balance}
      />

      <DynamicQrPaymentDialog open={qrOpen} onOpenChange={setQrOpen} billingId={id} />

      <EInvoiceIssueDialog
        open={einvoiceOpen}
        onOpenChange={setEinvoiceOpen}
        billingId={id}
      />

      <ConfirmDialog
        open={voidOpen}
        onOpenChange={(o) => { setVoidOpen(o); if (!o) setVoidReason(""); }}
        title="Huỷ hoá đơn"
        description={
          <div className="space-y-2">
            <p>Vui lòng nhập lý do huỷ hoá đơn (tối thiểu 5 ký tự)</p>
            <input
              className="w-full rounded-md border px-3 py-2 text-sm"
              placeholder="Lý do huỷ..."
              value={voidReason}
              onChange={(e) => setVoidReason(e.target.value)}
            />
          </div>
        }
        confirmLabel="Huỷ hoá đơn"
        variant="destructive"
        onConfirm={() => { if (voidReason.length >= 5) handleVoid(voidReason); else toast.error("Lý do tối thiểu 5 ký tự"); }}
      />

      <Dialog open={examAdjustOpen} onOpenChange={setExamAdjustOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Điều chỉnh phí khám</DialogTitle>
            <DialogDescription>
              Sửa đơn giá (có thể về 0) hoặc giảm giá %, kèm lý do. Thao tác được ghi nhật ký.
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-4">
            <div className="space-y-1">
              <Label htmlFor="exam-unit-price">Đơn giá (VND)</Label>
              <Input
                id="exam-unit-price"
                type="number"
                min={0}
                value={examUnitPrice}
                onChange={(e) => setExamUnitPrice(e.target.value)}
              />
            </div>
            <div className="space-y-1">
              <Label htmlFor="exam-discount">Giảm giá (%)</Label>
              <Input
                id="exam-discount"
                type="number"
                min={0}
                max={100}
                value={examDiscount}
                onChange={(e) => setExamDiscount(e.target.value)}
              />
            </div>
            <div className="space-y-1">
              <Label htmlFor="exam-reason">Lý do điều chỉnh <span className="text-red-500">*</span></Label>
              <Textarea
                id="exam-reason"
                placeholder="Nhập lý do điều chỉnh phí khám..."
                value={examReason}
                onChange={(e) => setExamReason(e.target.value)}
              />
            </div>
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setExamAdjustOpen(false)}>Huỷ</Button>
            <Button onClick={handleSubmitExamAdjust} disabled={adjustExamFee.isPending}>
              Lưu điều chỉnh
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}

function SummaryRow({ label, value, className }: { label: string; value: string; className?: string }) {
  return (
    <div className="flex items-center justify-between">
      <span className="text-muted-foreground">{label}</span>
      <span className={className}>{value}</span>
    </div>
  );
}
