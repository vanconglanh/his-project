using Dapper;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Reports;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Infrastructure.Reports;

/// <summary>
/// Dich vu bao cao chinh — dung Dapper raw SQL.
/// Voi period >= 30 ngay, uu tien doc cache table; fallback live query.
/// </summary>
public class ReportingServiceImpl : IReportingService
{
    private readonly IDapperConnectionFactory _db;
    private readonly IReportCache _cache;
    private readonly IBranchProvider _branch;

    // Chi goi tu request HTTP (handler Reports) nen IBranchProvider luon co context tu BranchScopeMiddleware.
    // KHONG goi tu background job (job khong co branch context -> filter se an du lieu cac chi nhanh).
    public ReportingServiceImpl(IDapperConnectionFactory db, IReportCache cache, IBranchProvider branch)
    {
        _db = db;
        _cache = cache;
        _branch = branch;
    }

    // --- Nhan dien xet nghiem HbA1c (chung cho moi query) ---
    // Du lieu import tu SUNS dung nhieu ma: HBA1C, HBA1C_(NGSP), HBA1C_(IFCC), HBA1C/MÁU,
    // ĐỊNH_LƯỢNG_HBA1C... -> khong the loc bang danh sach ma cung. Nhan dien theo A1C trong
    // ma HOAC ten, cong ma LOINC 4548-4.
    private const string Hba1cMatch =
        "(UPPER(r.test_code) LIKE '%A1C%' OR UPPER(r.test_name) LIKE '%A1C%' OR r.test_code = '4548-4')";
    // Gia tri so nam o cot `value` (fallback result_value) duoi dang CHUOI; value_numeric
    // thuong NULL voi du lieu SUNS. Loc khoang 3..20 de LAY RIENG don vi % (NGSP) va loai
    // cac dong IFCC mmol/mol (gia tri >20) lan gia tri rac.
    private const string Hba1cValue =
        "CAST(NULLIF(COALESCE(r.value, r.result_value), '') AS DECIMAL(6,2))";
    private const string Hba1cValidPct = Hba1cValue + " BETWEEN 3 AND 20";
    // Dung trong SELECT sau GROUP BY patient_id: 1 BN co the co nhieu dong (IFCC+NGSP) cung
    // performed_at -> lay trung binh cac gia tri % hop le.
    private const string Hba1cValueAgg = "AVG(" + Hba1cValue + ")";

    public async Task<RevenueReportResponse> GetRevenueReportAsync(
        int tenantId, string period, DateOnly from, DateOnly to, Guid? clinicId,
        CancellationToken ct = default)
    {
        var days = to.DayNumber - from.DayNumber;
        if (days >= 30)
        {
            var periodKey = $"{period}_{from:yyyy-MM-dd}_{to:yyyy-MM-dd}";
            // TODO(branch): ReportingServiceImpl chua nhan IBranchProvider -> cache dang dung chung
            // toan tenant (branchId=null). Can bo sung branch context khi co thoi gian de tach cache
            // theo chi nhanh dung nhu rep_*_cache da doi unique key (xem migration 9087).
            var cached = await _cache.GetAsync("diab_his_rep_daily_revenue_cache", tenantId, periodKey, branchId: null, ct: ct);
            if (cached is not null)
            {
                // simple stub — real impl would deserialize
            }
        }

        using var conn = _db.CreateConnection();
        // Dashboard/Reports fix 2026-11-10: theo ngay thanh toan (finalized_at) + tap status
        // day du + paid_amount (truoc loc 'FINALIZED' + created_at -> rong/sai voi hoa don da thu / LEG).
        var sql = $@"
            SELECT
                DATE_FORMAT(COALESCE(i.finalized_at, i.created_at), '%Y-%m-%d') AS label,
                COALESCE(SUM(i.paid_amount), 0)    AS value
            FROM diab_his_bil_billing i
            WHERE i.tenant_id = @tenantId
              AND COALESCE(i.finalized_at, i.created_at) BETWEEN @from AND @to
              AND i.status IN ('PAID','PARTIAL_PAID','FINALIZED')
              AND i.deleted_at IS NULL
              AND {BranchSql.Condition("i")}
            GROUP BY label
            ORDER BY label";

        var rows = (await conn.QueryAsync<dynamic>(sql, new
        {
            tenantId = tenantId,
            from = from.ToDateTime(TimeOnly.MinValue),
            to = to.ToDateTime(TimeOnly.MaxValue),
            branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter
        })).ToList();

        var series = rows
            .Select(r => new ChartDataPoint((string)r.label, (decimal)r.value))
            .ToList();

        var total = series.Sum(s => s.Value);

        return new RevenueReportResponse(period, from, to, total, rows.Count, 0m, total, series);
    }

    public async Task<IReadOnlyList<DoctorKpiResponse>> GetDoctorKpiAsync(
        int tenantId, DateOnly from, DateOnly to, int top,
        CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var sql = $@"
            SELECT
                e.doctor_id                                    AS DoctorId,
                u.full_name                                    AS DoctorName,
                COUNT(e.id)                                    AS TotalEncounters,
                COALESCE(SUM(i.paid_amount), 0)               AS TotalRevenue,
                COALESCE(AVG(i.paid_amount), 0)               AS AvgRevenuePerEncounter,
                COUNT(DISTINCT p.id)                           AS PrescriptionCount
            FROM diab_his_enc_encounters e
            JOIN diab_his_sec_users u ON u.id = e.doctor_id
            -- BM-104/dashboard fix: hoa don sau khi thu tien co status PAID/PARTIAL_PAID (khong phai
            -- FINALIZED). Dung paid_amount (tien thuc thu) + tap status day du -> tranh doanh thu = 0.
            LEFT JOIN diab_his_bil_billing i
                   ON i.encounter_id = e.id
                  AND i.status IN ('PAID','PARTIAL_PAID','FINALIZED')
                  AND i.deleted_at IS NULL
            LEFT JOIN diab_his_pha_prescriptions p ON p.encounter_id = e.id AND p.deleted_at IS NULL
            WHERE e.tenant_id = @tenantId
              AND e.deleted_at IS NULL
              AND DATE(COALESCE(e.started_at, e.created_at)) BETWEEN @from AND @to
              AND {BranchSql.Condition("e")}
            GROUP BY e.doctor_id, u.full_name
            ORDER BY TotalRevenue DESC
            LIMIT @top";

        var rows = await conn.QueryAsync<dynamic>(sql, new
        {
            tenantId = tenantId,
            from = from.ToDateTime(TimeOnly.MinValue),
            to = to.ToDateTime(TimeOnly.MaxValue),
            top,
            branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter
        });

        return rows.Select(r => new DoctorKpiResponse(
            Guid.TryParse((string?)r.DoctorId, out var gid) ? gid : Guid.Empty,
            (string?)r.DoctorName ?? "",
            (long)(r.TotalEncounters ?? 0L),
            (decimal)(r.TotalRevenue ?? 0m),
            (decimal)(r.AvgRevenuePerEncounter ?? 0m),
            (long)(r.PrescriptionCount ?? 0L)
        )).ToList();
    }

    public async Task<IReadOnlyList<TopDrugResponse>> GetTopDrugsAsync(
        int tenantId, DateOnly from, DateOnly to, int top,
        CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        // Dung bang thuc: diab_his_pha_prescription_items, diab_his_pha_drugs, diab_his_pha_prescriptions
        // diab_his_pha_prescription_items khong co unit_price -> lay sell_price tu diab_his_pha_drugs
        var sql = $@"
            SELECT
                di.drug_id                           AS DrugId,
                -- Fix: thuoc import tu SUNS co name_vi/name_en = NULL, ten that nam o cot `name`.
                COALESCE(NULLIF(TRIM(d.name_vi),''), NULLIF(TRIM(d.name_en),''), d.name, d.generic_name) AS DrugName,
                d.generic_name                       AS ActiveIngredient,
                SUM(di.quantity)                     AS QuantityDispensed,
                SUM(di.quantity * COALESCE(d.sell_price, 0)) AS TotalRevenue,
                COUNT(DISTINCT di.prescription_id)   AS PrescriptionCount
            FROM diab_his_pha_prescription_items di
            JOIN diab_his_pha_drugs d ON d.id = di.drug_id
            JOIN diab_his_pha_prescriptions p ON p.id = di.prescription_id
            WHERE p.tenant_id = @tenantId
              AND DATE(p.created_at) BETWEEN @from AND @to
              AND di.deleted_at IS NULL AND p.deleted_at IS NULL
              AND {BranchSql.Condition("p")}
            GROUP BY di.drug_id, d.name_vi, d.name_en, d.name, d.generic_name
            ORDER BY TotalRevenue DESC
            LIMIT @top";

        var rows = await conn.QueryAsync<dynamic>(sql, new
        {
            tenantId = tenantId,
            from = from.ToDateTime(TimeOnly.MinValue),
            to = to.ToDateTime(TimeOnly.MaxValue),
            top,
            branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter
        });

        return rows.Select(r => new TopDrugResponse(
            r.DrugId is Guid gid ? gid : (Guid.TryParse((string?)r.DrugId, out var pgid) ? pgid : Guid.Empty),
            r.DrugName is null ? "" : (string)r.DrugName,
            (string?)r.ActiveIngredient,
            r.QuantityDispensed is null ? 0 : (int)(decimal)r.QuantityDispensed,
            r.TotalRevenue is null ? 0m : (decimal)r.TotalRevenue,
            r.PrescriptionCount is null ? 0 : (int)(long)r.PrescriptionCount
        )).ToList();
    }

    public async Task<DiabetesCohortResponse> GetDiabetesCohortAsync(
        int tenantId, DateOnly from, DateOnly to,
        CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();

        // Phan bo THAT theo HbA1c moi nhat moi BN (den @to) — dung chung nhan dien HbA1c + gia tri %
        // da chuan hoa, de khop voi card "HbA1c kiem soat tot" (cohort detailed) va kpi-summary.
        var distSql = $@"
            WITH latest AS (
                SELECT r.patient_id, MAX(r.performed_at) AS last_dt
                FROM diab_his_lab_results r
                WHERE r.tenant_id = @tenantId AND r.deleted_at IS NULL
                  AND {Hba1cMatch} AND {Hba1cValidPct}
                  AND r.performed_at <= @to
                GROUP BY r.patient_id
            ),
            per_patient AS (
                SELECT r.patient_id, {Hba1cValueAgg} AS hba1c
                FROM diab_his_lab_results r
                JOIN latest l ON l.patient_id = r.patient_id AND l.last_dt = r.performed_at
                WHERE r.tenant_id = @tenantId AND r.deleted_at IS NULL
                  AND {Hba1cMatch} AND {Hba1cValidPct}
                GROUP BY r.patient_id
            )
            SELECT
                SUM(CASE WHEN hba1c <  6               THEN 1 ELSE 0 END) AS b_lt6,
                SUM(CASE WHEN hba1c >= 6 AND hba1c < 7 THEN 1 ELSE 0 END) AS b_67,
                SUM(CASE WHEN hba1c >= 7 AND hba1c < 8 THEN 1 ELSE 0 END) AS b_78,
                SUM(CASE WHEN hba1c >= 8 AND hba1c < 9 THEN 1 ELSE 0 END) AS b_89,
                SUM(CASE WHEN hba1c >= 9              THEN 1 ELSE 0 END) AS b_ge9,
                COUNT(*)                                                 AS total,
                AVG(hba1c)                                               AS avg_hba1c
            FROM per_patient";

        var r = await conn.QueryFirstOrDefaultAsync<dynamic>(distSql, new
        {
            tenantId = tenantId,
            to = to.ToDateTime(TimeOnly.MaxValue)
        });

        int lt6 = (int)(r?.b_lt6 ?? 0L), b67 = (int)(r?.b_67 ?? 0L), b78 = (int)(r?.b_78 ?? 0L),
            b89 = (int)(r?.b_89 ?? 0L), ge9 = (int)(r?.b_ge9 ?? 0L);
        int total = (int)(r?.total ?? 0L);
        decimal avgHba1c = r?.avg_hba1c is null ? 0m : Math.Round((decimal)r.avg_hba1c, 2);

        decimal Pct(int n) => total > 0 ? Math.Round((decimal)n / total * 100, 1) : 0m;
        var buckets = new List<HbA1cBucket>
        {
            new("<6", lt6, Pct(lt6)),
            new("6-7", b67, Pct(b67)),
            new("7-8", b78, Pct(b78)),
            new("8-9", b89, Pct(b89)),
            new(">=9", ge9, Pct(ge9)),
        };
        var pctControlled = Pct(lt6) + Pct(b67);

        return new DiabetesCohortResponse(
            $"{from:yyyy-MM}",
            total,
            avgHba1c,
            pctControlled,
            total > 0 ? Math.Round(100m - pctControlled, 1) : 0m,
            buckets);
    }

    public async Task<DiabetesCohortDetailedResponse> GetDiabetesCohortDetailedAsync(
        int tenantId, DateOnly asOf, string? dmType,
        CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var asOfDt = asOf.ToDateTime(TimeOnly.MaxValue);

        // ---- 1) Cohort theo loai DM (T1=E10*, T2=E11*, GDM=O24*) ----
        // dmType filter chi anh huong totalPatients; by_type van tach day du de FE hien chi tiet.
        var dmTypeWhere = (dmType?.ToUpperInvariant()) switch
        {
            "T1"  => "AND d.icd10_code LIKE 'E10%'",
            "T2"  => "AND d.icd10_code LIKE 'E11%'",
            "GDM" => "AND d.icd10_code LIKE 'O24%'",
            // Mo rong: dai thao duong gom E10-E14 (ke ca E12/E13/E14 "DM khac/khong dac hieu") + GDM O24.
            _     => "AND (d.icd10_code REGEXP '^E1[0-4]' OR d.icd10_code LIKE 'O24%')"
        };

        var byTypeSql = $@"
            SELECT
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'E10%' THEN v.patient_id END) AS t1,
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'E11%' THEN v.patient_id END) AS t2,
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'O24%' THEN v.patient_id END) AS gdm,
                COUNT(DISTINCT v.patient_id)                                              AS total
            FROM diab_his_enc_diagnoses d
            JOIN diab_his_enc_encounters v ON v.id = d.encounter_id
            WHERE d.tenant_id = @tid
              AND d.deleted_at IS NULL
              AND COALESCE(v.started_at, v.created_at) <= @asOf
              {dmTypeWhere}";

        var byTypeRow = await conn.QueryFirstOrDefaultAsync<dynamic>(byTypeSql, new { tid = tenantId, asOf = asOfDt });
        int t1 = (int)(byTypeRow?.t1 ?? 0L);
        int t2 = (int)(byTypeRow?.t2 ?? 0L);
        int gdm = (int)(byTypeRow?.gdm ?? 0L);
        int totalCohort = (int)(byTypeRow?.total ?? 0L);

        // ---- 2) Phan bo HbA1c (latest per patient) ----
        // Lay HbA1c moi nhat cua moi BN tinh den asOf, bucket theo nguong lam sang.
        var hba1cSql = $@"
            WITH latest AS (
                SELECT r.patient_id, MAX(r.performed_at) AS last_dt
                FROM diab_his_lab_results r
                WHERE r.tenant_id = @tid
                  AND {Hba1cMatch} AND {Hba1cValidPct}
                  AND r.deleted_at IS NULL
                  AND r.performed_at <= @asOf
                GROUP BY r.patient_id
            ),
            per_patient AS (
                SELECT r.patient_id, {Hba1cValueAgg} AS hba1c
                FROM diab_his_lab_results r
                JOIN latest l ON l.patient_id = r.patient_id AND l.last_dt = r.performed_at
                WHERE r.tenant_id = @tid
                  AND {Hba1cMatch} AND {Hba1cValidPct}
                  AND r.deleted_at IS NULL
                GROUP BY r.patient_id
            )
            SELECT
                SUM(CASE WHEN hba1c <  7                THEN 1 ELSE 0 END) AS lt_7,
                SUM(CASE WHEN hba1c >= 7 AND hba1c < 8  THEN 1 ELSE 0 END) AS between_7_8,
                SUM(CASE WHEN hba1c >= 8 AND hba1c < 9  THEN 1 ELSE 0 END) AS between_8_9,
                SUM(CASE WHEN hba1c >= 9                THEN 1 ELSE 0 END) AS gt_9
            FROM per_patient";

        var hRow = await conn.QueryFirstOrDefaultAsync<dynamic>(hba1cSql, new { tid = tenantId, asOf = asOfDt });
        var hba1c = new DiabetesHba1cDistribution(
            (int)(hRow?.lt_7 ?? 0L),
            (int)(hRow?.between_7_8 ?? 0L),
            (int)(hRow?.between_8_9 ?? 0L),
            (int)(hRow?.gt_9 ?? 0L));

        // ---- 3) Bien chung (distinct patient_id co dau hieu) ----
        const string compSql = @"
            SELECT
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'H36%'
                                      OR d.icd10_code LIKE 'E10.3%'
                                      OR d.icd10_code LIKE 'E11.3%' THEN v.patient_id END) AS retinopathy,
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'G63%'
                                      OR d.icd10_code LIKE 'E10.4%'
                                      OR d.icd10_code LIKE 'E11.4%' THEN v.patient_id END) AS neuropathy,
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'N08%'
                                      OR d.icd10_code LIKE 'E10.2%'
                                      OR d.icd10_code LIKE 'E11.2%' THEN v.patient_id END) AS nephropathy,
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'I20%'
                                      OR d.icd10_code LIKE 'I21%'
                                      OR d.icd10_code LIKE 'I22%'
                                      OR d.icd10_code LIKE 'I23%'
                                      OR d.icd10_code LIKE 'I24%'
                                      OR d.icd10_code LIKE 'I25%' THEN v.patient_id END) AS cad,
                COUNT(DISTINCT CASE WHEN d.icd10_code LIKE 'I70%'
                                      OR d.icd10_code LIKE 'I73%' THEN v.patient_id END) AS pad
            FROM diab_his_enc_diagnoses d
            JOIN diab_his_enc_encounters v ON v.id = d.encounter_id
            WHERE d.tenant_id = @tid
              AND d.deleted_at IS NULL
              AND COALESCE(v.started_at, v.created_at) <= @asOf";

        var cRow = await conn.QueryFirstOrDefaultAsync<dynamic>(compSql, new { tid = tenantId, asOf = asOfDt });
        var comp = new DiabetesComplications(
            (int)(cRow?.retinopathy ?? 0L),
            (int)(cRow?.neuropathy ?? 0L),
            (int)(cRow?.nephropathy ?? 0L),
            (int)(cRow?.cad ?? 0L),
            (int)(cRow?.pad ?? 0L));

        return new DiabetesCohortDetailedResponse(
            asOf,
            totalCohort,
            new DiabetesCohortByType(t1, t2, gdm),
            hba1c,
            comp);
    }

    public async Task<DashboardOverviewResponse> GetDashboardOverviewAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var today = DateTime.Today;

        var bc = BranchSql.Condition("");
        var sql = $@"
            SELECT
                (SELECT COUNT(*) FROM diab_his_enc_encounters WHERE tenant_id = @tid AND {bc} AND DATE(started_at) = @today AND status != 'CANCELLED' AND deleted_at IS NULL) AS today_enc,
                (SELECT COUNT(*) FROM diab_his_enc_encounters WHERE tenant_id = @tid AND {bc} AND status = 'WAITING' AND deleted_at IS NULL) AS waiting,
                -- BM-53: sau khi thu tien status chuyen sang PAID/PARTIAL_PAID, khong phai FINALIZED
                -- Dung paid_amount (so tien da thu thuc te) thay vi patient_payable.
                -- Dashboard fix 2026-11-10: hoa don LEG import tu SUNS co created_at = thoi diem sync
                -- (hom nay) nhung finalized_at = ngay kham/thanh toan that -> dung ngay thanh toan
                -- (COALESCE finalized_at, created_at) de khong gom doanh thu lich su vao hom nay.
                (SELECT COALESCE(SUM(paid_amount),0) FROM diab_his_bil_billing WHERE tenant_id = @tid AND {bc} AND DATE(COALESCE(finalized_at, created_at)) = @today AND status IN ('PAID','PARTIAL_PAID','FINALIZED') AND deleted_at IS NULL) AS today_rev,
                (SELECT COUNT(*) FROM diab_his_pha_stock WHERE tenant_id = @tid AND {bc} AND quantity <= 0) AS low_stock,
                (SELECT COUNT(*) FROM diab_his_pha_stock WHERE tenant_id = @tid AND {bc} AND exp_date BETWEEN @today AND DATE_ADD(@today, INTERVAL 30 DAY)) AS near_expiry,
                (SELECT COUNT(*) FROM diab_his_int_bhyt_exports WHERE tenant_id = @tid AND {bc} AND status = 'SUBMITTED') AS bhyt_pending,
                (SELECT COUNT(*) FROM diab_his_pha_prescriptions WHERE tenant_id = @tid AND {bc} AND dtqg_code IS NULL AND status NOT IN ('DRAFT','CANCELLED') AND deleted_at IS NULL) AS dtqg_failed";

        var r = await conn.QueryFirstOrDefaultAsync<dynamic>(sql, new
        {
            tid = tenantId,
            today = today.Date,
            branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter
        });

        return new DashboardOverviewResponse(
            (int)(r?.today_enc ?? 0),
            (int)(r?.waiting ?? 0),
            (decimal)(r?.today_rev ?? 0m),
            (int)(r?.low_stock ?? 0),
            (int)(r?.near_expiry ?? 0),
            (int)(r?.bhyt_pending ?? 0),
            (int)(r?.dtqg_failed ?? 0));
    }

    public async Task<IReadOnlyList<ChartDataPoint>> GetRevenueTrendAsync(
        int tenantId, int days, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var from = DateTime.Today.AddDays(-days);

        return await RevenueTrendCoreAsync(conn, tenantId, from, DateTime.Today.AddDays(1).AddTicks(-1));
    }

    public async Task<IReadOnlyList<ChartDataPoint>> GetRevenueTrendRangeAsync(
        int tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        return await RevenueTrendCoreAsync(conn, tenantId,
            from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MaxValue));
    }

    // Dashboard fix 2026-11-10: gom theo NGAY THANH TOAN (finalized_at, fallback created_at)
    // + status PAID/PARTIAL_PAID/FINALIZED + paid_amount. Truoc day loc status='FINALIZED'
    // (khong con hoa don nao o trang thai nay sau khi thu tien) -> bieu do luon rong.
    private async Task<IReadOnlyList<ChartDataPoint>> RevenueTrendCoreAsync(
        System.Data.IDbConnection conn, int tenantId, DateTime from, DateTime to)
    {
        var sql = $@"
            SELECT DATE_FORMAT(COALESCE(finalized_at, created_at),'%Y-%m-%d') AS label, COALESCE(SUM(paid_amount),0) AS value
            FROM diab_his_bil_billing
            WHERE tenant_id = @tid AND COALESCE(finalized_at, created_at) BETWEEN @from AND @to
              AND status IN ('PAID','PARTIAL_PAID','FINALIZED') AND deleted_at IS NULL
              AND {BranchSql.Condition("")}
            GROUP BY label ORDER BY label";

        var rows = await conn.QueryAsync<dynamic>(sql, new { tid = tenantId, from, to, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter });
        return rows.Select(r => new ChartDataPoint((string)r.label, (decimal)r.value)).ToList();
    }

    public async Task<DashboardKpiSummaryResponse> GetDashboardKpiSummaryAsync(
        int tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();

        var fromDt = from.ToDateTime(TimeOnly.MinValue);
        var toDt = to.ToDateTime(TimeOnly.MaxValue);
        // Ky truoc: cung do dai, ket thuc ngay truoc @from.
        var lenDays = to.DayNumber - from.DayNumber + 1;
        var prevTo = from.AddDays(-1);
        var prevFrom = prevTo.AddDays(-(lenDays - 1));
        var prevFromDt = prevFrom.ToDateTime(TimeOnly.MinValue);
        var prevToDt = prevTo.ToDateTime(TimeOnly.MaxValue);

        var p = new
        {
            tid = tenantId,
            from = fromDt, to = toDt,
            pfrom = prevFromDt, pto = prevToDt,
            fromDate = from.ToString("yyyy-MM-dd"),
            branchId = _branch.BranchId,
            ignoreBranch = _branch.IgnoreBranchFilter,
        };
        var bc = BranchSql.Condition("");
        var bcb = BranchSql.Condition("b");
        var bce = BranchSql.Condition("e");
        var bcr = BranchSql.Condition("r");

        // ---- Doanh thu ky hien tai / ky truoc (theo ngay thanh toan finalized_at) ----
        var revSql = $@"
            SELECT
              (SELECT COALESCE(SUM(paid_amount),0) FROM diab_his_bil_billing
                 WHERE tenant_id=@tid AND status IN ('PAID','PARTIAL_PAID','FINALIZED') AND deleted_at IS NULL AND {bc}
                   AND COALESCE(finalized_at, created_at) BETWEEN @from AND @to) AS cur,
              (SELECT COALESCE(SUM(paid_amount),0) FROM diab_his_bil_billing
                 WHERE tenant_id=@tid AND status IN ('PAID','PARTIAL_PAID','FINALIZED') AND deleted_at IS NULL AND {bc}
                   AND COALESCE(finalized_at, created_at) BETWEEN @pfrom AND @pto) AS prev";
        var rev = await conn.QueryFirstAsync<(decimal Cur, decimal Prev)>(revSql, p);

        // ---- Luot kham ky hien tai / ky truoc (status != CANCELLED, theo started_at/created_at) ----
        var encSql = $@"
            SELECT
              (SELECT COUNT(*) FROM diab_his_enc_encounters
                 WHERE tenant_id=@tid AND status <> 'CANCELLED' AND deleted_at IS NULL AND {bc}
                   AND COALESCE(started_at, created_at) BETWEEN @from AND @to) AS cur,
              (SELECT COUNT(*) FROM diab_his_enc_encounters
                 WHERE tenant_id=@tid AND status <> 'CANCELLED' AND deleted_at IS NULL AND {bc}
                   AND COALESCE(started_at, created_at) BETWEEN @pfrom AND @pto) AS prev";
        var enc = await conn.QueryFirstAsync<(long Cur, long Prev)>(encSql, p);

        // ---- Benh nhan moi ky hien tai / ky truoc (theo created_at) ----
        const string newPatSql = @"
            SELECT
              (SELECT COUNT(*) FROM diab_his_pat_patients
                 WHERE tenant_id=@tid AND deleted_at IS NULL AND created_at BETWEEN @from AND @to) AS cur,
              (SELECT COUNT(*) FROM diab_his_pat_patients
                 WHERE tenant_id=@tid AND deleted_at IS NULL AND created_at BETWEEN @pfrom AND @pto) AS prev";
        var newPat = await conn.QueryFirstAsync<(long Cur, long Prev)>(newPatSql, p);

        // ---- Benh nhan tai kham trong ky (co luot kham trong ky VA tung kham truoc @from) ----
        var returning = await conn.ExecuteScalarAsync<long>($@"
            SELECT COUNT(*) FROM (
              SELECT e.patient_id
              FROM diab_his_enc_encounters e
              WHERE e.tenant_id=@tid AND e.deleted_at IS NULL AND e.status <> 'CANCELLED' AND {bce}
                AND COALESCE(e.started_at, e.created_at) BETWEEN @from AND @to
                AND EXISTS (
                  SELECT 1 FROM diab_his_enc_encounters e2
                  WHERE e2.patient_id=e.patient_id AND e2.tenant_id=@tid AND e2.deleted_at IS NULL
                    AND COALESCE(e2.started_at, e2.created_at) < @from)
              GROUP BY e.patient_id) x", p);

        // ---- Dang cho / dang kham ngay hien tai (realtime) ----
        var live = await conn.QueryFirstAsync<(long Waiting, long InProgress)>($@"
            SELECT
              (SELECT COUNT(*) FROM diab_his_enc_encounters WHERE tenant_id=@tid AND {bc} AND status='WAITING' AND deleted_at IS NULL) AS waiting,
              (SELECT COUNT(*) FROM diab_his_enc_encounters WHERE tenant_id=@tid AND {bc} AND status='IN_PROGRESS' AND deleted_at IS NULL) AS in_progress", p);

        // ---- Doanh thu theo nhom dich vu (theo ngay thanh toan) ----
        var groupRows = (await conn.QueryAsync<(string ItemType, decimal Amount)>($@"
            SELECT bi.item_type, COALESCE(SUM(bi.line_total),0) AS amount
            FROM diab_his_bil_billing_items bi
            JOIN diab_his_bil_billing b ON b.id=bi.billing_id
            WHERE b.tenant_id=@tid AND b.deleted_at IS NULL AND {bcb}
              AND b.status IN ('PAID','PARTIAL_PAID','FINALIZED')
              AND COALESCE(b.finalized_at, b.created_at) BETWEEN @from AND @to
            GROUP BY bi.item_type", p)).ToList();

        static string GroupLabel(string? t) => (t ?? "").ToUpperInvariant() switch
        {
            "SERVICE" => "Khám & dịch vụ",
            "LAB" => "Xét nghiệm",
            "RAD" or "RADIOLOGY" => "Chẩn đoán hình ảnh",
            "DRUG" => "Thuốc",
            "PACKAGE" => "Gói dịch vụ",
            "PROCEDURE" => "Thủ thuật",
            _ => "Khác"
        };
        var revenueByGroup = groupRows
            .GroupBy(r => GroupLabel(r.ItemType))
            .Select(g => new RevenueGroupItem(g.Key, g.Sum(x => x.Amount)))
            .OrderByDescending(x => x.Amount)
            .ToList();

        // ---- Cong no con phai thu (as-of hien tai) ----
        var debt = await conn.ExecuteScalarAsync<decimal?>($@"
            SELECT COALESCE(SUM(balance),0) FROM diab_his_bil_billing
            WHERE tenant_id=@tid AND deleted_at IS NULL AND {bc}
              AND status IN ('FINALIZED','PARTIAL_PAID') AND balance > 0", p) ?? 0m;

        // ---- Lich hen hom nay + ti le den kham ----
        var appt = await conn.QueryFirstAsync<(long Total, long Attended)>($@"
            SELECT
              SUM(CASE WHEN DATE(appointment_at)=CURDATE() THEN 1 ELSE 0 END) AS total,
              SUM(CASE WHEN DATE(appointment_at)=CURDATE()
                        AND status IN ('COMPLETED','CHECKED_IN','ARRIVED','DONE','CONFIRMED') THEN 1 ELSE 0 END) AS attended
            FROM diab_his_sch_appointments
            WHERE tenant_id=@tid AND deleted_at IS NULL AND {bc}", p);
        var attendanceRate = appt.Total > 0 ? Math.Round((decimal)appt.Attended / appt.Total * 100, 1) : 0m;

        // ---- Qua han tai kham ----
        var recallOverdue = await conn.ExecuteScalarAsync<long>($@"
            SELECT COUNT(*) FROM diab_his_cli_followup_recall
            WHERE tenant_id=@tid AND deleted_at IS NULL AND {bc}
              AND due_date < CURDATE()
              AND status NOT IN ('DONE','COMPLETED','CANCELLED','CONTACTED')", p);

        // ---- HbA1c dat muc tieu (<7) tren BN co ket qua moi nhat tinh den @to ----
        var hba1c = await conn.QueryFirstOrDefaultAsync<(long Controlled, long Total)>($@"
            WITH latest AS (
              SELECT r.patient_id, MAX(r.performed_at) AS last_dt
              FROM diab_his_lab_results r
              WHERE r.tenant_id=@tid AND {Hba1cMatch} AND {Hba1cValidPct} AND {bcr}
                AND r.deleted_at IS NULL AND r.performed_at <= @to
              GROUP BY r.patient_id),
            per_patient AS (
              SELECT r.patient_id, {Hba1cValueAgg} AS hba1c
              FROM diab_his_lab_results r
              JOIN latest l ON l.patient_id=r.patient_id AND l.last_dt=r.performed_at
              WHERE r.tenant_id=@tid AND {Hba1cMatch} AND {Hba1cValidPct} AND {bcr} AND r.deleted_at IS NULL
              GROUP BY r.patient_id)
            SELECT
              SUM(CASE WHEN hba1c < 7 THEN 1 ELSE 0 END) AS controlled,
              COUNT(*) AS total
            FROM per_patient", p);
        var hbaControlledPct = hba1c.Total > 0 ? Math.Round((decimal)hba1c.Controlled / hba1c.Total * 100, 1) : 0m;

        // ---- BN nguy co cao ----
        var highRisk = await conn.ExecuteScalarAsync<long>(@"
            SELECT COUNT(*) FROM diab_his_cli_patient_risk_flag
            WHERE tenant_id=@tid AND risk_level IN ('HIGH','VERY_HIGH','CRITICAL')", p);

        // ---- BHYT cho xu ly ----
        var bhytPending = await conn.ExecuteScalarAsync<long>($@"
            SELECT COUNT(*) FROM diab_his_int_bhyt_exports
            WHERE tenant_id=@tid AND {bc} AND status = 'SUBMITTED'", p);

        static decimal? Pct(decimal cur, decimal prev) => prev != 0 ? Math.Round((cur - prev) / prev * 100, 1) : (decimal?)null;

        return new DashboardKpiSummaryResponse(
            from, to,
            new KpiCompare(rev.Cur, rev.Prev, Pct(rev.Cur, rev.Prev)),
            new KpiCompare(enc.Cur, enc.Prev, Pct(enc.Cur, enc.Prev)),
            new KpiCompare(newPat.Cur, newPat.Prev, Pct(newPat.Cur, newPat.Prev)),
            (int)returning,
            (int)live.Waiting,
            (int)live.InProgress,
            revenueByGroup,
            debt,
            (int)appt.Total,
            (int)appt.Attended,
            attendanceRate,
            (int)recallOverdue,
            (int)hba1c.Controlled,
            (int)hba1c.Total,
            hbaControlledPct,
            (int)highRisk,
            (int)bhytPending);
    }

    public async Task<IReadOnlyList<ActivityItemResponse>> GetRecentActivityAsync(
        int tenantId, int limit, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        if (limit <= 0) limit = 12;

        // Gom hoat dong tu nhieu nguon (moi nguon lay @limit ban ghi moi nhat) roi tron + cat @limit.
        var sql = @"
            SELECT * FROM (
              (SELECT CAST(e.id AS CHAR) AS id, 'ENCOUNTER_OPENED' AS type,
                      CONCAT('Lượt khám', COALESCE(CONCAT(': ', p.full_name), '')) AS description,
                      COALESCE(u.full_name, 'Hệ thống') AS actor,
                      COALESCE(e.started_at, e.created_at) AS created_at
               FROM diab_his_enc_encounters e
               LEFT JOIN diab_his_pat_patients p ON p.id = e.patient_id
               LEFT JOIN diab_his_sec_users u ON u.id = e.doctor_id
               WHERE e.tenant_id=@tid AND e.deleted_at IS NULL AND e.status<>'CANCELLED'
               ORDER BY created_at DESC LIMIT @limit)
              UNION ALL
              (SELECT CAST(pay.id AS CHAR), 'PAYMENT_RECEIVED',
                      CONCAT('Thu tiền: ', FORMAT(pay.amount,0), ' đ'), 'Thu ngân',
                      COALESCE(pay.paid_at, pay.created_at)
               FROM diab_his_bil_payments pay
               WHERE pay.tenant_id=@tid
               ORDER BY COALESCE(pay.paid_at, pay.created_at) DESC LIMIT @limit)
              UNION ALL
              (SELECT CAST(pr.id AS CHAR), 'PRESCRIPTION_ISSUED',
                      CONCAT('Kê đơn thuốc', COALESCE(CONCAT(': ', p2.full_name), '')), 'Bác sĩ', pr.created_at
               FROM diab_his_pha_prescriptions pr
               LEFT JOIN diab_his_pat_patients p2 ON p2.id = pr.patient_id
               WHERE pr.tenant_id=@tid AND pr.deleted_at IS NULL
               ORDER BY pr.created_at DESC LIMIT @limit)
              UNION ALL
              (SELECT CAST(p3.id AS CHAR), 'PATIENT_REGISTERED',
                      CONCAT('Tiếp nhận bệnh nhân mới: ', p3.full_name), 'Lễ tân', p3.created_at
               FROM diab_his_pat_patients p3
               WHERE p3.tenant_id=@tid AND p3.deleted_at IS NULL
               ORDER BY p3.created_at DESC LIMIT @limit)
              UNION ALL
              (SELECT CAST(lr.id AS CHAR), 'LAB_RESULT_READY',
                      CONCAT('Có kết quả: ', COALESCE(lr.test_name,'xét nghiệm')), 'Xét nghiệm', lr.performed_at
               FROM diab_his_lab_results lr
               WHERE lr.tenant_id=@tid AND lr.deleted_at IS NULL AND lr.performed_at IS NOT NULL
               ORDER BY lr.performed_at DESC LIMIT @limit)
            ) t
            ORDER BY created_at DESC
            LIMIT @limit";

        var rows = await conn.QueryAsync<(string Id, string Type, string Description, string Actor, DateTime CreatedAt)>(
            sql, new { tid = tenantId, limit });

        return rows.Select(r => new ActivityItemResponse(
            r.Id, r.Type, r.Description, r.Actor,
            new DateTimeOffset(DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc)))).ToList();
    }

    public async Task<IReadOnlyList<ChartDataPoint>> GetEncountersTrendAsync(
        int tenantId, int days, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        return await EncountersTrendCoreAsync(conn, tenantId,
            DateTime.Today.AddDays(-days), DateTime.Today.AddDays(1).AddTicks(-1));
    }

    public async Task<IReadOnlyList<ChartDataPoint>> GetEncountersTrendRangeAsync(
        int tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        return await EncountersTrendCoreAsync(conn, tenantId,
            from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MaxValue));
    }

    private async Task<IReadOnlyList<ChartDataPoint>> EncountersTrendCoreAsync(
        System.Data.IDbConnection conn, int tenantId, DateTime from, DateTime to)
    {
        var sql = $@"
            SELECT DATE_FORMAT(COALESCE(started_at, created_at),'%Y-%m-%d') AS label, COUNT(*) AS value
            FROM diab_his_enc_encounters
            WHERE tenant_id = @tid AND COALESCE(started_at, created_at) BETWEEN @from AND @to
              AND status != 'CANCELLED' AND deleted_at IS NULL
              AND {BranchSql.Condition("")}
            GROUP BY label ORDER BY label";

        var rows = await conn.QueryAsync<dynamic>(sql, new { tid = tenantId, from, to, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter });
        return rows.Select(r => new ChartDataPoint((string)r.label, (decimal)(long)r.value)).ToList();
    }

    public async Task<IReadOnlyList<AlertResponse>> GetAlertsAsync(
        int tenantId, string? severity, string? type, CancellationToken ct = default)
    {
        // Stub: aggregate alerts from multiple sources in a real impl.
        // Return mock data to satisfy the endpoint shape.
        var alerts = new List<AlertResponse>();
        return await Task.FromResult<IReadOnlyList<AlertResponse>>(alerts);
    }

    // ================= F7: Report endpoint con stub — bo sung service that ================= //

    public async Task<IReadOnlyList<ServiceRevenueResponse>> GetRevenueByServiceAsync(
        int tenantId, DateOnly from, DateOnly to, int top,
        CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var fromDt = from.ToDateTime(TimeOnly.MinValue);
        var toDt   = to.ToDateTime(TimeOnly.MaxValue);

        // Khong tinh item_type = DRUG vi da co bao cao rieng pharmacy/top-drugs
        var sql = $@"
            SELECT
                bi.code             AS ServiceCode,
                bi.name             AS ServiceName,
                bi.item_type        AS ItemType,
                COUNT(*)            AS Cnt,
                SUM(bi.line_total)  AS TotalRevenue
            FROM diab_his_bil_billing_items bi
            JOIN diab_his_bil_billing b ON b.id = bi.billing_id
            WHERE b.tenant_id = @tenantId
              AND b.deleted_at IS NULL
              AND b.status IN ('PAID','PARTIAL_PAID','FINALIZED')
              AND bi.item_type <> 'DRUG'
              AND COALESCE(b.finalized_at, b.created_at) BETWEEN @from AND @to
              AND {BranchSql.Condition("b")}
            GROUP BY COALESCE(bi.code, bi.name), bi.code, bi.name, bi.item_type
            ORDER BY TotalRevenue DESC
            LIMIT @top";

        var rows = (await conn.QueryAsync<dynamic>(sql, new { tenantId, from = fromDt, to = toDt, top, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter })).ToList();

        var grandTotal = await conn.ExecuteScalarAsync<decimal?>(
            $@"SELECT COALESCE(SUM(bi.line_total), 0)
              FROM diab_his_bil_billing_items bi
              JOIN diab_his_bil_billing b ON b.id = bi.billing_id
              WHERE b.tenant_id = @tenantId
                AND b.deleted_at IS NULL
                AND b.status IN ('PAID','PARTIAL_PAID','FINALIZED')
                AND bi.item_type <> 'DRUG'
                AND COALESCE(b.finalized_at, b.created_at) BETWEEN @from AND @to
                AND {BranchSql.Condition("b")}",
            new { tenantId, from = fromDt, to = toDt, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter }) ?? 0m;

        return rows.Select(r =>
        {
            decimal revenue = (decimal)(r.TotalRevenue ?? 0m);
            var pct = grandTotal > 0 ? Math.Round(revenue / grandTotal * 100, 1) : 0m;
            return new ServiceRevenueResponse(
                (string?)r.ServiceCode,
                (string)r.ServiceName,
                (string)r.ItemType,
                (int)(long)r.Cnt,
                revenue,
                pct);
        }).ToList();
    }

    public async Task<IReadOnlyList<PaymentMethodBreakdownResponse>> GetRevenueByPaymentMethodAsync(
        int tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var fromDt = from.ToDateTime(TimeOnly.MinValue);
        var toDt   = to.ToDateTime(TimeOnly.MaxValue);

        var rows = await conn.QueryAsync<(string Method, decimal Amount, string Status)>(
            $@"SELECT method, amount, status
              FROM diab_his_bil_payments
              WHERE tenant_id = @tenantId
                AND COALESCE(paid_at, created_at) BETWEEN @from AND @to
                AND {BranchSql.Condition("")}",
            new { tenantId, from = fromDt, to = toDt, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter });

        return PaymentBreakdownCalculator.CalculateBreakdown(rows);
    }

    public async Task<CashierDailySummaryResponse> GetCashierDailySummaryAsync(
        int tenantId, DateOnly date, Guid? cashierId, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd   = date.ToDateTime(TimeOnly.MaxValue);
        var cashierIdStr = cashierId?.ToString();

        var payments = (await conn.QueryAsync<(string Method, decimal Amount, string Status)>(
            $@"SELECT method, amount, status
              FROM diab_his_bil_payments
              WHERE tenant_id = @tenantId
                AND COALESCE(paid_at, created_at) BETWEEN @dayStart AND @dayEnd
                AND (@cashierId IS NULL OR paid_by = @cashierId)
                AND {BranchSql.Condition("")}",
            new { tenantId, dayStart, dayEnd, cashierId = cashierIdStr, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter })).ToList();

        var (totalRevenue, _, totalRefunds) = PaymentBreakdownCalculator.Summarize(payments);
        var byMethod = PaymentBreakdownCalculator.CalculateBreakdown(payments);

        var totalInvoices = await conn.ExecuteScalarAsync<int>(
            $@"SELECT COUNT(DISTINCT billing_id)
              FROM diab_his_bil_payments
              WHERE tenant_id = @tenantId
                AND status = @completed
                AND COALESCE(paid_at, created_at) BETWEEN @dayStart AND @dayEnd
                AND (@cashierId IS NULL OR paid_by = @cashierId)
                AND {BranchSql.Condition("")}",
            new { tenantId, completed = PaymentStatus.Completed, dayStart, dayEnd, cashierId = cashierIdStr, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter });

        var shiftAgg = await conn.QueryFirstOrDefaultAsync<(decimal? Opening, decimal? Closing)>(
            $@"SELECT SUM(opening_balance) AS opening, SUM(closing_balance) AS closing
              FROM diab_his_bil_cashier_shifts
              WHERE tenant_id = @tenantId
                AND shift_date = @shiftDate
                AND (@cashierId IS NULL OR cashier_user_id = @cashierId)
                AND {BranchSql.Condition("")}",
            // MySqlConnector khong bind duoc DateOnly -> truyen chuoi yyyy-MM-dd (khop cot DATE)
            new { tenantId, shiftDate = date.ToString("yyyy-MM-dd"), cashierId = cashierIdStr, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter });

        return new CashierDailySummaryResponse(
            date,
            totalRevenue,
            totalInvoices,
            totalRefunds,
            byMethod,
            shiftAgg.Opening ?? 0m,
            shiftAgg.Closing ?? 0m);
    }

    public async Task<DebtsAgingResponse> GetDebtsAgingAsync(
        int tenantId, DateOnly asOf, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var asOfEnd = asOf.ToDateTime(TimeOnly.MaxValue);
        var asOfDate = asOf.ToDateTime(TimeOnly.MinValue);

        // Cong no = hoa don da chot (FINALIZED/PARTIAL_PAID) con balance > 0.
        // LIMIT 500 — cung mot quy uoc voi GetReportPdfHandler (bao cao chi tiet, khong phai so lieu ke toan chinh xac tuyet doi).
        var rows = (await conn.QueryAsync<(string Id, string? BillNo, string PatientId, decimal Balance, DateTime CreatedAt, DateTime? PaymentDueDate)>(
            $@"SELECT b.id, b.bill_no, b.patient_id, b.balance, b.created_at, b.payment_due_date
              FROM diab_his_bil_billing b
              WHERE b.tenant_id = @tenantId
                AND b.deleted_at IS NULL
                AND b.status IN ('FINALIZED','PARTIAL_PAID')
                AND b.balance > 0
                AND b.created_at <= @asOfEnd
                AND {BranchSql.Condition("b")}
              ORDER BY b.balance DESC
              LIMIT 500",
            new { tenantId, asOfEnd, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter })).ToList();

        if (rows.Count == 0)
            return new DebtsAgingResponse(0, 0, 0, 0, 0, Array.Empty<DebtDetailItem>());

        var patientIds = rows.Select(r => r.PatientId).Distinct().ToList();
        var patientNames = new Dictionary<string, string>();
        var names = await conn.QueryAsync<(string Id, string FullName)>(
            "SELECT id, full_name FROM diab_his_pat_patients WHERE tenant_id = @tenantId AND id IN @ids AND deleted_at IS NULL",
            new { tenantId, ids = patientIds });
        foreach (var (id, fn) in names) patientNames[id] = fn;

        var details = rows.Select(r =>
        {
            var days = (int)(asOfDate.Date - r.CreatedAt.Date).TotalDays;
            if (days < 0) days = 0;
            return new DebtDetailItem(
                r.BillNo ?? $"HD-{r.Id[..8]}",
                patientNames.TryGetValue(r.PatientId, out var pn) ? pn : "—",
                r.Balance,
                days,
                r.PaymentDueDate.HasValue ? DateOnly.FromDateTime(r.PaymentDueDate.Value) : null);
        }).ToList();

        return DebtAgingCalculator.Calculate(details);
    }

    public async Task<BhytSummaryResponse> GetBhytSummaryAsync(
        int tenantId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var fromPeriod = from.ToString("yyyy-MM");
        var toPeriod   = to.ToString("yyyy-MM");

        // Nguon du lieu: diab_his_bhyt_exports (co cot that: export_period, total_records,
        // total_amount, status). Bang diab_his_int_bhyt_exports KHONG co cot so lieu (chi
        // luu file/trang thai) nen truoc day query bi loi Unknown column 'encounter_count'.
        var sql = @"
            SELECT
                COALESCE(SUM(total_records), 0)                                              AS total_cards,
                COALESCE(SUM(total_amount), 0)                                               AS claimed,
                COALESCE(SUM(CASE WHEN status = 'APPROVED' THEN total_amount ELSE 0 END), 0) AS paid,
                COALESCE(SUM(CASE WHEN status = 'REJECTED' THEN total_amount ELSE 0 END), 0) AS rejected,
                COALESCE(SUM(CASE WHEN status NOT IN ('APPROVED','REJECTED') THEN 1 ELSE 0 END), 0) AS pending
            FROM diab_his_bhyt_exports
            WHERE tenant_id = @tenantId
              AND deleted_at IS NULL
              AND export_period BETWEEN @fromPeriod AND @toPeriod";

        var r = await conn.QueryFirstOrDefaultAsync<dynamic>(sql, new { tenantId, fromPeriod, toPeriod });

        decimal claimed  = (decimal)(r?.claimed ?? 0m);
        decimal paid     = (decimal)(r?.paid ?? 0m);
        decimal rejected = (decimal)(r?.rejected ?? 0m);
        int totalCards   = Convert.ToInt32(r?.total_cards ?? 0);
        int pending      = Convert.ToInt32(r?.pending ?? 0);
        var rejectionRate = claimed > 0 ? Math.Round(rejected / claimed * 100, 1) : 0m;

        return new BhytSummaryResponse(totalCards, claimed, paid, rejected, rejectionRate, pending);
    }

    public async Task<InventoryValueResponse> GetInventoryValueAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();

        // Gia tri ton kho = so luong con lai * gia nhap tung lo (import_price tren diab_his_pha_stock),
        // chi tinh thuoc con han (giong dieu kien dung trong GetReportPdfHandler.Pharmacy).
        var sql = $@"
            SELECT
                COALESCE(NULLIF(TRIM(d.drug_category), ''), 'Khác') AS category,
                SUM(s.quantity * s.import_price)                    AS value,
                COUNT(DISTINCT d.id)                                AS sku_count
            FROM diab_his_pha_stock s
            JOIN diab_his_pha_drugs d ON d.id = s.drug_id
            WHERE d.tenant_id = @tenantId
              AND s.tenant_id = @tenantId
              AND d.deleted_at IS NULL
              AND d.is_active = 1
              AND s.quantity > 0
              AND (s.exp_date IS NULL OR s.exp_date >= CURDATE())
              AND {BranchSql.Condition("s")}
            GROUP BY category
            ORDER BY value DESC";

        var rows = (await conn.QueryAsync<(string Category, decimal Value, int SkuCount)>(sql, new { tenantId, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter })).ToList();
        var byCategory = rows.Select(r => new InventoryCategoryItem(r.Category, r.Value, r.SkuCount)).ToList();
        var totalValue = byCategory.Sum(x => x.Value);

        var totalSkus = await conn.ExecuteScalarAsync<int>(
            $@"SELECT COUNT(DISTINCT d.id)
              FROM diab_his_pha_stock s
              JOIN diab_his_pha_drugs d ON d.id = s.drug_id
              WHERE d.tenant_id = @tenantId
                AND s.tenant_id = @tenantId
                AND d.deleted_at IS NULL
                AND d.is_active = 1
                AND s.quantity > 0
                AND (s.exp_date IS NULL OR s.exp_date >= CURDATE())
                AND {BranchSql.Condition("s")}",
            new { tenantId, branchId = _branch.BranchId, ignoreBranch = _branch.IgnoreBranchFilter });

        return new InventoryValueResponse(totalValue, totalSkus, byCategory);
    }
}
