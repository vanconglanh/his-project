using Dapper;
using Microsoft.Extensions.Logging;
using ProDiabHis.Application.Billing;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Infrastructure.Billing;

/// <summary>
/// Gom items tu encounter: dich vu chi dinh (hien chua co bang luu tru — bo qua) +
/// CLS orders (Lab/Rad) + phieu phat thuoc (dispense).
///
/// GHI CHU D11/Task-3 (goi dinh muc tra truoc): thay vi goi lai IPackageEntitlementService.QuoteAsync
/// tai day (co the cho ket qua SAI vi dinh muc cho cac nguon LAB_ORDER/RAD_ORDER/PRESCRIPTION da
/// duoc TRU THAT (ConsumeAsync) ngay luc tao chi dinh/ke don - xem AppointmentHandlers/ClsHandlers/
/// PrescriptionHandlers), ham nay tra cuu TRUC TIEP cac dong diab_his_pkg_usage_logs (action=DEDUCT,
/// chua bi REVERSE) da duoc ghi cho tung nguon o buoc do. Neu tim thay: line_total chi tinh tren
/// phan VUOT dinh muc (excess_quantity), discount_percent = ty le da duoc dinh muc chi tra, va set
/// covered_by_subscription_id / covered_by_usage_log_id de doi soat (D11). Cach nay tranh double-charge
/// (khong tinh tien phan da duoc dinh muc chi tra) ma cung khong "an" mien phi 1 dong hoa don khong co
/// deduction that su dung sau. QuoteAsync (preview, khong side-effect) chi phu hop de hien thi UI
/// TRUOC khi luu (form ke don) - da dung o do, khong phai o buoc tinh hoa don nay.
///
/// GHI CHU BUG FIX (Thao, xem yeu cau QC): ban goc tham chieu cac bang LEGACY khong
/// ton tai tren schema hien tai (his_encounter_services, his_cls_orders,
/// his_dispense_records, his_dispense_items, his_drugs) khien tao hoa don luon 500.
/// Da doi lai dung ten bang/cot thuc te (doi chieu db/migrations):
///   - his_cls_orders            -> diab_his_cli_lab_orders + diab_his_cli_rad_orders
///                                  (gia lay tu catalog diab_his_dict_lab_tests /
///                                   diab_his_dict_rad_procedures theo ma test/thu thuat,
///                                   vi 2 bang order khong tu luu gia)
///   - his_dispense_records/items -> diab_his_pha_dispense_records + diab_his_pha_dispense_items
///                                  (gia = unit_cost, khong co unit_price)
///   - his_drugs                 -> diab_his_pha_drugs
///   - his_encounter_services    -> KHONG TON TAI trong schema (chua co tinh nang chi dinh
///                                  dich vu roi luu vao bang rieng theo encounter). Bo qua
///                                  nguon nay, tra danh sach rong thay vi query bang khong
///                                  ton tai (tranh 500).
/// </summary>
public class BillingCalculatorImpl : IBillingCalculator
{
    private readonly IDapperConnectionFactory _db;
    private readonly ILogger<BillingCalculatorImpl> _logger;
    private readonly IServicePriceResolver _priceResolver;

    public BillingCalculatorImpl(IDapperConnectionFactory db, ILogger<BillingCalculatorImpl> logger,
        IServicePriceResolver priceResolver)
    {
        _db = db;
        _logger = logger;
        _priceResolver = priceResolver;
    }

    public async Task<List<BillingItem>> BuildItemsFromEncounterAsync(
        Guid encounterId, int tenantId, bool includeDispensing, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var items = new List<BillingItem>();
        var eid = encounterId.ToString();

        // 1. PHI KHAM — moi luot kham luon co 1 dong phi kham (quy tac nghiep vu).
        //    Dich vu kham: encounter.exam_service_id -> patient.exam_service_id -> KBTH (mac dinh).
        //    Gia lay tu bang gia chi nhanh (IServicePriceResolver) -> gia goc dich vu.
        //    Neu luot thuoc goi dinh muc (covered_by_subscription_id) -> gia tri phai tra = 0 "Trong goi".
        //    KHONG ap cho luot LEG import tu SUNS (encounter_no LEG-*).
        try
        {
            var examItem = await BuildExamFeeItemAsync(conn, encounterId, tenantId, ct);
            if (examItem != null) items.Add(examItem);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Khong the dung dong phi kham cho encounter {EncounterId}, bo qua.", encounterId);
        }

        // 2. CLS Orders (Lab + Rad) — dung dung ten bang: diab_his_cli_lab_orders / diab_his_cli_rad_orders
        try
        {
            var labOrders = await conn.QueryAsync<dynamic>(
                @"SELECT o.id, o.test_code AS code, o.test_name AS name,
                         COALESCE(t.default_price, 0) AS price, o.quantity
                  FROM diab_his_cli_lab_orders o
                  LEFT JOIN diab_his_dict_lab_tests t ON t.code = o.test_code
                  WHERE o.encounter_id = @eid AND o.tenant_id = @tenantId
                    AND o.status <> 'cancelled' AND o.deleted_at IS NULL",
                new { eid, tenantId });

            foreach (var o in labOrders)
            {
                var price = (decimal)o.price;
                var item = new BillingItem
                {
                    TenantId = tenantId,
                    ItemType = "LAB",
                    RefId = Guid.TryParse((string)o.id, out var labId) ? labId : null,
                    Code = (string?)o.code,
                    Name = (string)o.name,
                    Quantity = Convert.ToDecimal(o.quantity),
                    UnitPrice = price,
                    LineTotal = price * Convert.ToDecimal(o.quantity)
                };
                if (labId != Guid.Empty) await ApplyPackageCoverageAsync(conn, tenantId, "LAB_ORDER", labId, null, item);
                items.Add(item);
            }

            var radOrders = await conn.QueryAsync<dynamic>(
                @"SELECT o.id, o.procedure_code AS code, o.procedure_name AS name,
                         COALESCE(r.default_price, 0) AS price, o.quantity
                  FROM diab_his_cli_rad_orders o
                  LEFT JOIN diab_his_dict_rad_procedures r ON r.code = o.procedure_code
                  WHERE o.encounter_id = @eid AND o.tenant_id = @tenantId
                    AND o.status <> 'cancelled' AND o.deleted_at IS NULL",
                new { eid, tenantId });

            foreach (var o in radOrders)
            {
                var price = (decimal)o.price;
                var item = new BillingItem
                {
                    TenantId = tenantId,
                    ItemType = "RAD",
                    RefId = Guid.TryParse((string)o.id, out var radId) ? radId : null,
                    Code = (string?)o.code,
                    Name = (string)o.name,
                    Quantity = Convert.ToDecimal(o.quantity),
                    UnitPrice = price,
                    LineTotal = price * Convert.ToDecimal(o.quantity)
                };
                if (radId != Guid.Empty) await ApplyPackageCoverageAsync(conn, tenantId, "RAD_ORDER", radId, null, item);
                items.Add(item);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Khong the doc chi dinh CLS cho encounter {EncounterId}, bo qua nguon nay.", encounterId);
        }

        // 3. Phieu phat thuoc (dispense) — dung dung ten bang: diab_his_pha_dispense_records/items
        if (includeDispensing)
        {
            try
            {
                var dispenseItems = await conn.QueryAsync<dynamic>(
                    // K-404/K-405: dong ke don Khong thu (charge_status = NO_CHARGE) khong vao hoa don; gia ban lay
                    // don gia ke don (prescription_items.unit_price) de khop tam tinh + man Cho lap hoa don,
                    // khong co thi giu gia von lo (unit_cost) nhu truoc.
                    @"SELECT di.id, di.prescription_item_id, di.drug_id, d.name, di.quantity,
                             COALESCE(NULLIF(pi.unit_price, 0), di.unit_cost, 0) AS unit_cost
                      FROM diab_his_pha_dispense_records dr
                      JOIN diab_his_pha_dispense_items di ON di.dispense_record_id = dr.id
                      JOIN diab_his_pha_drugs d ON d.id = di.drug_id
                      LEFT JOIN diab_his_pha_prescription_items pi ON pi.id = di.prescription_item_id AND pi.tenant_id = dr.tenant_id
                      WHERE COALESCE(pi.charge_status, 'CHARGE') <> 'NO_CHARGE'
                        AND dr.prescription_id IN (
                                SELECT id FROM diab_his_pha_prescriptions
                                WHERE encounter_id = @eid AND tenant_id = @tenantId)
                        AND dr.tenant_id = @tenantId
                        AND dr.status IN ('DISPENSED', 'PARTIAL')
                        AND di.deleted_at IS NULL",
                    new { eid, tenantId });

                foreach (var di in dispenseItems)
                {
                    var qty = (decimal)di.quantity;
                    var price = (decimal)di.unit_cost;
                    var item = new BillingItem
                    {
                        TenantId = tenantId,
                        ItemType = "DRUG",
                        RefId = Guid.TryParse((string)di.drug_id, out var drugId) ? drugId : null,
                        Name = (string)di.name,
                        Quantity = qty,
                        UnitPrice = price,
                        LineTotal = qty * price,
                        BhytApplicable = true
                    };
                    // Nguon deduct cua thuoc la PRESCRIPTION, khoa theo prescription_item_id (source_item_id
                    // trong pkg_usage_logs) - xem CreatePrescriptionHandler.
                    if (Guid.TryParse((string?)di.prescription_item_id, out var presItemId) && presItemId != Guid.Empty)
                        await ApplyPackageCoverageAsync(conn, tenantId, "PRESCRIPTION", null, presItemId, item);
                    items.Add(item);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Khong the doc phieu phat thuoc cho encounter {EncounterId}, bo qua nguon nay.", encounterId);
            }
        }

        return items;
    }

    /// <summary>
    /// Dung dong PHI KHAM cho 1 luot kham. Resolve dich vu kham theo thu tu uu tien:
    /// encounter.exam_service_id -> patient.exam_service_id -> dich vu KBTH (mac dinh) cua tenant.
    /// Gia lay qua IServicePriceResolver (bang gia chi nhanh) -> gia goc dich vu. Tra null neu:
    /// luot LEG import (encounter_no LEG-*), khong tim thay encounter, hoac tenant chua co dich vu kham nao.
    /// </summary>
    private async Task<BillingItem?> BuildExamFeeItemAsync(
        System.Data.IDbConnection conn, Guid encounterId, int tenantId, CancellationToken ct)
    {
        var enc = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT e.exam_service_id, e.patient_id, e.branch_id, e.encounter_no,
                     e.covered_by_subscription_id,
                     p.exam_service_id AS patient_exam_service_id
              FROM diab_his_enc_encounters e
              LEFT JOIN diab_his_pat_patients p ON p.id = e.patient_id
              WHERE e.id = @eid AND e.tenant_id = @tenantId AND e.deleted_at IS NULL",
            new { eid = encounterId.ToString(), tenantId });
        if (enc == null) return null;

        // KHONG ap phi kham cho luot LEG import tu SUNS (da thanh toan ben SUNS).
        var encounterNo = (string?)enc.encounter_no;
        if (encounterNo != null && encounterNo.StartsWith("LEG-")) return null;

        var examServiceId = (string?)enc.exam_service_id ?? (string?)enc.patient_exam_service_id;
        var branchId = enc.branch_id == null ? (int?)null : Convert.ToInt32(enc.branch_id);

        // Load dich vu kham (theo id uu tien, neu khong co thi fallback KBTH cua tenant).
        var svc = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT id, code, name, vat_rate, price FROM diab_his_bil_services
              WHERE tenant_id = @tenantId AND is_active = 1
                AND ((@sid IS NOT NULL AND id = @sid) OR (@sid IS NULL AND code = 'KBTH'))
              ORDER BY (id = @sid) DESC LIMIT 1",
            new { tenantId, sid = examServiceId });
        // Neu id uu tien khong tra ve (dich vu bi xoa/doi) -> fallback KBTH.
        if (svc == null && examServiceId != null)
        {
            svc = await conn.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT id, code, name, vat_rate, price FROM diab_his_bil_services
                  WHERE tenant_id = @tenantId AND code = 'KBTH' AND is_active = 1 LIMIT 1",
                new { tenantId });
        }
        if (svc == null) return null; // tenant chua seed dich vu kham

        var serviceId = Guid.Parse((string)svc.id);
        var basePrice = (decimal)svc.price;
        var vatRate = Convert.ToInt32(svc.vat_rate);

        // Gia theo bang gia chi nhanh (BR-73) -> gia goc dich vu neu khong co override.
        decimal unitPrice = basePrice;
        string? priceSource = null;
        Guid? priceOverrideId = null;
        var resolved = await _priceResolver.ResolveAsync(
            tenantId, serviceId, branchId, DateOnly.FromDateTime(DateTime.UtcNow), ct);
        if (resolved != null)
        {
            unitPrice = resolved.Price;
            priceSource = resolved.PriceSource;
            priceOverrideId = resolved.PriceOverrideId;
        }

        Guid? coveredBySub = Guid.TryParse((string?)enc.covered_by_subscription_id, out var subId) && subId != Guid.Empty
            ? subId : null;

        return ExamFeeLogic.BuildItem(new ExamFeeLogic.ExamFeeInput(
            tenantId, serviceId, (string)svc.code, (string)svc.name, vatRate,
            unitPrice, priceSource, priceOverrideId, coveredBySub));
    }

    /// <summary>
    /// D11 - tra cuu dong diab_his_pkg_usage_logs (action=DEDUCT, chua bi REVERSE) da ghi luc
    /// tao chi dinh CLS / ke don thuoc de biet phan da duoc dinh muc goi chi tra, roi dieu chinh
    /// item hoa don: chi tinh tien phan VUOT dinh muc (excess), danh dau covered_by_subscription_id /
    /// covered_by_usage_log_id. Neu khong tim thay log nao (khong dung goi / chua tru) -> giu nguyen
    /// gia goc, khong doi gi (dam bao khong "mien phi" khi khong co deduction that su).
    /// </summary>
    private static async Task ApplyPackageCoverageAsync(
        System.Data.IDbConnection conn, int tenantId, string sourceType, Guid? sourceId, Guid? sourceItemId, BillingItem item)
    {
        var log = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT l.id, l.subscription_id, l.covered_quantity, l.excess_quantity
              FROM diab_his_pkg_usage_logs l
              WHERE l.tenant_id=@tenantId AND l.source_type=@sourceType
                AND (@sourceId IS NULL OR l.source_id=@sourceId)
                AND (@sourceItemId IS NULL OR l.source_item_id=@sourceItemId)
                AND l.action='DEDUCT'
                AND NOT EXISTS (SELECT 1 FROM diab_his_pkg_usage_logs r WHERE r.reversal_of_id=l.id AND r.action='REVERSE')
              ORDER BY l.used_at DESC LIMIT 1",
            new
            {
                tenantId,
                sourceType,
                sourceId = sourceId?.ToString(),
                sourceItemId = sourceItemId?.ToString()
            });

        if (log == null) return;

        var coveredQty = (decimal)log.covered_quantity;
        var excessQty = (decimal)log.excess_quantity;
        if (coveredQty <= 0) return;

        var totalQty = coveredQty + excessQty;
        item.LineTotal = totalQty > 0 ? Math.Round(item.UnitPrice * excessQty, 2) : 0;
        item.DiscountPercent = totalQty > 0 ? Math.Round(coveredQty / totalQty * 100, 2) : 100;
        item.CoveredBySubscriptionId = Guid.Parse((string)log.subscription_id);
        item.CoveredByUsageLogId = Guid.Parse((string)log.id);
    }
}
