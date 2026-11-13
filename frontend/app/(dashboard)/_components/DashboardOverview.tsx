"use client";
// Rework 2026-11-10: bộ lọc kỳ + KPI so sánh kỳ trước + bổ sung chỉ số BI (doanh thu theo nhóm,
// công nợ, lịch hẹn, tái khám, lâm sàng ĐTĐ, BHYT). Mọi query backend lọc theo tenant.
import { useState, useCallback, useEffect, useMemo } from "react";
import { useTranslations } from "next-intl";
import {
  TrendingUp,
  Stethoscope,
  Users,
  UserPlus,
  RefreshCw,
  Repeat,
  CalendarClock,
  Wallet,
  AlertTriangle,
  ShieldCheck,
  ClipboardList,
} from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { format } from "date-fns";
import { vi } from "date-fns/locale";

import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { KpiCard } from "@/components/domain/KpiCard";
import { AlertBanner } from "@/components/domain/AlertBanner";
import { RevenueTrendChart } from "@/components/domain/charts/RevenueTrendChart";
import { EncountersTrendChart } from "@/components/domain/charts/EncountersTrendChart";
import { HorizontalBarChart } from "@/components/domain/charts/HorizontalBarChart";
import { Hba1cDistributionChart } from "@/components/domain/charts/Hba1cDistributionChart";
import { ComplicationsRateChart } from "@/components/domain/charts/ComplicationsRateChart";
import { RecentActivityTimeline, type ActivityItem } from "@/components/domain/RecentActivityTimeline";
import {
  useKpiSummary,
  useRevenueTrend,
  useEncountersTrend,
  useTopDoctors,
  useTopDrugs,
  useHba1cDistribution,
  useDashboardAlerts,
  useRecentActivity,
} from "@/lib/hooks/use-dashboard";
import { useDiabetesCohort } from "@/lib/hooks/use-reports";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { PERIOD_OPTIONS, resolvePeriod, type PeriodPreset } from "@/lib/dashboard-period";
import { cn } from "@/lib/utils";

function ChartCard({
  title,
  loading,
  error,
  children,
  className,
}: {
  title: string;
  loading?: boolean;
  error?: boolean;
  children: React.ReactNode;
  className?: string;
}) {
  return (
    <Card className={cn("flex flex-col", className)}>
      <CardHeader className="pb-2">
        <CardTitle className="text-sm font-semibold">{title}</CardTitle>
      </CardHeader>
      <CardContent className="flex-1 pt-0">
        {error ? (
          <div className="flex h-48 items-center justify-center rounded-md border border-dashed">
            <p className="text-sm text-muted-foreground">Chưa có dữ liệu</p>
          </div>
        ) : loading ? (
          <Skeleton className="h-48 w-full" />
        ) : (
          children
        )}
      </CardContent>
    </Card>
  );
}

const vnd = (v: number) =>
  new Intl.NumberFormat("vi-VN", { style: "currency", currency: "VND", maximumFractionDigits: 0 }).format(v);
const num = (v: number) => new Intl.NumberFormat("vi-VN").format(v);

/** Ô chỉ số phụ nhỏ gọn (không có so sánh). */
function StatTile({
  title,
  value,
  sub,
  icon: Icon,
  tone,
}: {
  title: string;
  value: string;
  sub?: string;
  icon: React.ElementType;
  tone?: "default" | "warning" | "danger" | "success";
}) {
  return (
    <Card className="flex-1 min-w-[160px]">
      <CardHeader className="flex flex-row items-center justify-between pb-1">
        <CardTitle className="text-xs font-medium text-muted-foreground">{title}</CardTitle>
        <Icon
          className={cn(
            "h-4 w-4 shrink-0 text-muted-foreground",
            tone === "warning" && "text-amber-500",
            tone === "danger" && "text-red-500",
            tone === "success" && "text-emerald-600"
          )}
        />
      </CardHeader>
      <CardContent>
        <div className="text-xl font-bold tabular-nums">{value}</div>
        {sub && <p className="text-xs text-muted-foreground mt-0.5">{sub}</p>}
      </CardContent>
    </Card>
  );
}

export function DashboardOverview() {
  const t = useTranslations("Dashboard");
  const qc = useQueryClient();
  const [lastRefresh, setLastRefresh] = useState<Date | null>(null);
  const [dismissed, setDismissed] = useState<Set<string>>(new Set());

  // Bộ lọc kỳ
  const [preset, setPreset] = useState<PeriodPreset>("30d");
  const [customFrom, setCustomFrom] = useState("");
  const [customTo, setCustomTo] = useState("");
  const period = useMemo(
    () => resolvePeriod(preset, { from: customFrom, to: customTo }),
    [preset, customFrom, customTo]
  );

  useEffect(() => {
    setLastRefresh(new Date());
  }, []);

  // Số liệu tài chính/kinh doanh (doanh thu, công nợ, lượt khám, BN mới/tái khám) chỉ admin thấy (quyền dashboard.finance, mặc định không cấp cho role nào).
  const { has } = usePermissions();
  const canViewRevenue = has("dashboard.finance");

  const { data: kpi, isLoading: kpiLoading } = useKpiSummary(period);
  const { data: revenueTrend, isLoading: revLoading, isError: revError } = useRevenueTrend(period, canViewRevenue);
  const { data: encountersTrend, isLoading: encLoading, isError: encError } = useEncountersTrend(period, canViewRevenue);
  const { data: topDoctors, isLoading: docLoading, isError: docError } = useTopDoctors(period, canViewRevenue);
  const { data: topDrugs, isLoading: drugLoading, isError: drugError } = useTopDrugs(period, canViewRevenue);
  const { data: hba1c, isLoading: hba1cLoading, isError: hba1cError } = useHba1cDistribution();
  const { data: alerts } = useDashboardAlerts();
  const { data: recentActivity } = useRecentActivity(12);
  const { data: cohort, isLoading: cohortLoading, isError: cohortError } = useDiabetesCohort();

  const handleRefresh = useCallback(async () => {
    await qc.invalidateQueries({ queryKey: ["dashboard"] });
    setLastRefresh(new Date());
  }, [qc]);

  const visibleAlerts = (alerts ?? []).filter((a) => !dismissed.has(a.id));

  const complicationData = cohort
    ? [
        { name: "Võng mạc", value: cohort.complications.retinopathy },
        { name: "Thần kinh", value: cohort.complications.neuropathy },
        { name: "Thận", value: cohort.complications.nephropathy },
        { name: "Tim mạch", value: cohort.complications.cad },
        { name: "Mạch ngoại", value: cohort.complications.pad },
      ]
    : [];

  const revenueGroupSeries =
    kpi?.revenue_by_group?.map((g) => ({ label: g.group, value: g.amount })) ?? [];

  return (
    <div className="space-y-6">
      {/* Header + bộ lọc kỳ */}
      <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h2 className="text-xl font-bold tracking-tight">{t("title")}</h2>
          <p className="text-sm text-muted-foreground" suppressHydrationWarning>
            {t("subtitle")}
            {lastRefresh && <> &middot; {format(lastRefresh, "HH:mm:ss", { locale: vi })}</>}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {preset === "custom" && (
            <>
              <input
                type="date"
                value={customFrom}
                onChange={(e) => setCustomFrom(e.target.value)}
                className="h-9 rounded-md border bg-background px-2 text-sm"
                aria-label="Từ ngày"
              />
              <span className="text-muted-foreground text-sm">—</span>
              <input
                type="date"
                value={customTo}
                onChange={(e) => setCustomTo(e.target.value)}
                className="h-9 rounded-md border bg-background px-2 text-sm"
                aria-label="Đến ngày"
              />
            </>
          )}
          <Select value={preset} onValueChange={(v) => setPreset(v as PeriodPreset)}>
            <SelectTrigger className="h-9 w-[130px]" aria-label="Chọn kỳ">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {PERIOD_OPTIONS.map((o) => (
                <SelectItem key={o.value} value={o.value}>
                  {o.label}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Button variant="outline" size="sm" onClick={handleRefresh} className="gap-2 shrink-0" aria-label="Làm mới dữ liệu">
            <RefreshCw className="h-4 w-4" />
            Làm mới
          </Button>
        </div>
      </div>

      {/* Alerts */}
      {visibleAlerts.length > 0 && (
        <AlertBanner alerts={visibleAlerts} onDismiss={(id) => setDismissed((prev) => new Set([...prev, id]))} />
      )}

      {/* KPI chính — so sánh kỳ trước. flex-wrap + flex-1 để card tự dồn lấp đầy khi ẩn card tài chính. */}
      <div className="flex flex-wrap gap-4">
        {canViewRevenue && (
          <KpiCard
            className="flex-1 min-w-[200px]"
            title="Doanh thu kỳ"
            value={kpi?.revenue ? vnd(kpi.revenue.current) : "—"}
            icon={TrendingUp}
            delta={kpi?.revenue?.change_pct ?? undefined}
            deltaLabel="so kỳ trước"
            loading={kpiLoading}
          />
        )}
        {canViewRevenue && (
          <>
          <KpiCard
            className="flex-1 min-w-[200px]"
            title="Lượt khám kỳ"
            value={kpi?.encounters ? num(kpi.encounters.current) : "—"}
            icon={Stethoscope}
            delta={kpi?.encounters?.change_pct ?? undefined}
            deltaLabel="so kỳ trước"
            loading={kpiLoading}
          />
          <KpiCard
            className="flex-1 min-w-[200px]"
            title="Bệnh nhân mới"
            value={kpi?.new_patients ? num(kpi.new_patients.current) : "—"}
            icon={UserPlus}
            delta={kpi?.new_patients?.change_pct ?? undefined}
            deltaLabel="so kỳ trước"
            loading={kpiLoading}
          />
          <KpiCard
            className="flex-1 min-w-[200px]"
            title="Bệnh nhân tái khám"
            value={kpi?.returning_patients != null ? num(kpi.returning_patients) : "—"}
            icon={Repeat}
            loading={kpiLoading}
          />
          </>
        )}
      </div>

      {/* Chỉ số phụ — flex-wrap + flex-1 min-w để lấp đầy lưới, không để ô trống khi ẩn card */}
      <div className="flex flex-wrap gap-3">
        <StatTile
          title="Đang chờ / đang khám"
          value={kpi ? `${num(kpi.waiting_now)} / ${num(kpi.in_progress_now)}` : "—"}
          icon={Users}
        />
        {canViewRevenue && (
          <StatTile
            title="Công nợ còn phải thu"
            value={kpi?.outstanding_debt != null ? vnd(kpi.outstanding_debt) : "—"}
            icon={Wallet}
            tone={kpi?.outstanding_debt ? "warning" : "default"}
          />
        )}
        <StatTile
          title="Lịch hẹn hôm nay"
          value={kpi ? num(kpi.appointments_today) : "—"}
          // Không có lịch hẹn -> không chia 0, hiển thị "—".
          sub={
            kpi
              ? kpi.appointments_today > 0
                ? `Đến khám ${kpi.attendance_rate}%`
                : "Chưa có lịch hẹn"
              : undefined
          }
          icon={CalendarClock}
        />
        <StatTile
          title="Quá hạn tái khám"
          value={kpi ? num(kpi.recall_overdue) : "—"}
          icon={AlertTriangle}
          tone={kpi?.recall_overdue ? "danger" : "default"}
        />
        <StatTile
          title="HbA1c đạt mục tiêu (<7%)"
          // Không có BN nào có HbA1c -> "—" thay vì 0%.
          value={kpi ? (kpi.hba1c_total > 0 ? `${kpi.hba1c_controlled_pct}%` : "—") : "—"}
          sub={
            kpi
              ? kpi.hba1c_total > 0
                ? `${kpi.hba1c_controlled}/${kpi.hba1c_total} BN có HbA1c`
                : "Chưa có kết quả HbA1c"
              : undefined
          }
          icon={ShieldCheck}
          tone="success"
        />
        <StatTile
          title="BHYT chờ xử lý"
          value={kpi ? num(kpi.bhyt_pending) : "—"}
          icon={ClipboardList}
        />
      </div>

      {/* Charts — flex-wrap + flex-1 min-w: khi ẩn card tài chính, card còn lại tự dồn/giãn full width. */}
      <div className="flex flex-wrap gap-4 [&>*]:flex-1 [&>*]:min-w-[320px]">
        {canViewRevenue && (
          <ChartCard title={t("chart.revenueTrend")} loading={revLoading} error={revError}>
            <RevenueTrendChart data={revenueTrend?.series ?? []} />
          </ChartCard>
        )}

        {canViewRevenue && (
          <ChartCard title={t("chart.encountersTrend")} loading={encLoading} error={encError}>
            <EncountersTrendChart data={encountersTrend?.series ?? []} />
          </ChartCard>
        )}

        {canViewRevenue && (
          <ChartCard title={t("chart.topDoctors")} loading={docLoading} error={docError}>
            <HorizontalBarChart data={topDoctors?.series ?? []} valueLabel="Doanh thu" color="var(--primary)" />
          </ChartCard>
        )}

        {canViewRevenue && (
          <ChartCard title={t("chart.topDrugs")} loading={drugLoading} error={drugError}>
            <HorizontalBarChart data={topDrugs?.series ?? []} valueLabel="Doanh thu" color="#8b5cf6" />
          </ChartCard>
        )}

        {canViewRevenue && (
          <ChartCard title="Doanh thu theo nhóm" loading={kpiLoading}>
            <HorizontalBarChart data={revenueGroupSeries} valueLabel="Doanh thu" color="#0ea5e9" />
          </ChartCard>
        )}
      </div>

      {/* Diabetes Section */}
      <div>
        <h3 className="text-base font-semibold mb-3">{t("diabetes.sectionTitle")}</h3>
        <div className="flex flex-wrap gap-4 [&>*]:flex-1 [&>*]:min-w-[320px]">
          <ChartCard title={t("diabetes.hba1cDistribution")} loading={hba1cLoading} error={hba1cError}>
            <Hba1cDistributionChart data={hba1c?.series ?? []} />
          </ChartCard>

          {/* Loading/403: ChartCard hiển thị skeleton khi đang tải, "Chưa có dữ liệu" khi lỗi/không quyền (không skeleton vĩnh viễn). */}
          <ChartCard title={t("diabetes.complicationsRate")} loading={cohortLoading} error={cohortError}>
            <ComplicationsRateChart data={complicationData} />
          </ChartCard>
        </div>

        {/* Cohort summary */}
        {cohort && (
          <div className="grid gap-3 sm:grid-cols-3 mt-4">
            <Card>
              <CardHeader className="pb-1">
                <CardTitle className="text-xs text-muted-foreground">{t("diabetes.totalPatients")}</CardTitle>
              </CardHeader>
              <CardContent>
                <span className="text-[length:var(--text-kpi)] leading-[var(--text-kpi--line-height)] font-bold tabular-nums">{cohort.total_patients}</span>
              </CardContent>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardTitle className="text-xs text-muted-foreground">{t("diabetes.hba1cControlled")}</CardTitle>
              </CardHeader>
              <CardContent>
                {(() => {
                  // Mau so thong nhat = so BN DTD CO ket qua HbA1c (tong cac bucket), KHONG phai tong BN DTD.
                  const d = cohort.hba1c_distribution;
                  const withHba1c = d.lt_7 + d.between_7_8 + d.between_8_9 + d.gt_9;
                  const pct = withHba1c > 0 ? ((d.lt_7 / withHba1c) * 100).toFixed(0) : "0";
                  return (
                    <>
                      <span className="text-[length:var(--text-kpi)] leading-[var(--text-kpi--line-height)] font-bold tabular-nums text-emerald-600">
                        {pct}%
                      </span>
                      <span className="text-sm text-muted-foreground ml-1">
                        ({d.lt_7}/{withHba1c} BN có HbA1c)
                      </span>
                    </>
                  );
                })()}
              </CardContent>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardTitle className="text-xs text-muted-foreground">{t("diabetes.type2")}</CardTitle>
              </CardHeader>
              <CardContent>
                <span className="text-[length:var(--text-kpi)] leading-[var(--text-kpi--line-height)] font-bold tabular-nums">{cohort.by_type.t2}</span>
              </CardContent>
            </Card>
          </div>
        )}
      </div>

      {/* Recent Activity */}
      <Card>
        <CardHeader>
          <CardTitle className="text-sm font-semibold">{t("recentActivity")}</CardTitle>
        </CardHeader>
        <CardContent>
          <RecentActivityTimeline
            items={recentActivity?.map(
              (a): ActivityItem => ({
                id: a.id,
                type: a.type as ActivityItem["type"],
                description: a.description,
                actor: a.actor,
                created_at: a.created_at,
              })
            )}
          />
        </CardContent>
      </Card>
    </div>
  );
}
