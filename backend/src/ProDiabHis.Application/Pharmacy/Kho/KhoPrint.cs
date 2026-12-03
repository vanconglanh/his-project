using System.Data;
using System.Globalization;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy.Approvals;
using ProDiabHis.Application.Reports;

namespace ProDiabHis.Application.Pharmacy.Kho;

/// <summary>Noi dung mot phieu kho de in PDF (PO, GRN, chuyen kho, kiem ke/dieu chinh).</summary>
public sealed class KhoPrintDocument
{
    public LetterheadDto Letterhead { get; set; } = KhoLetterhead.Fallback;
    public string Title { get; set; } = "";
    public string? DocNo { get; set; }
    public List<KeyValuePair<string, string>> Meta { get; set; } = new();
    public List<KhoColumn> Columns { get; set; } = new();
    public List<Dictionary<string, object?>> Rows { get; set; } = new();
    public Dictionary<string, object?>? Totals { get; set; }
    public string? Note { get; set; }
    public List<string> Signatures { get; set; } = new();
}

/// <summary>Render phieu kho ra PDF (QuestPDF) — implement o Infrastructure.</summary>
public interface IKhoDocPdfBuilder
{
    byte[] Build(KhoPrintDocument doc);
}

/// <summary>Letterhead phong kham (diab_his_sys_tenants) — cung nguon voi cac phieu in khac cua he thong.</summary>
public static class KhoLetterhead
{
    public static readonly LetterheadDto Fallback = new("Pro-Diab HIS", null, null, null, null, null, null, null);

    public static async Task<LetterheadDto> LoadAsync(IDbConnection conn, int tenantId)
    {
        var lh = await conn.QueryFirstOrDefaultAsync<LetterheadDto>(
            @"SELECT name AS ClinicName, cskcb_code AS CskcbCode, company_name AS CompanyName, address AS Address,
                     phone AS Phone, email AS Email, email_support AS EmailSupport, logo_url AS LogoUrl,
                     slogan AS Slogan, website AS Website
              FROM diab_his_sys_tenants WHERE id = @tenantId", new { tenantId });
        return lh ?? Fallback;
    }
}

public static class KhoPrintDocTypes
{
    public const string Po = "po";
    public const string Grn = "grn";
    public const string Transfer = "transfer";
    public const string Stocktake = "stocktake";
}

/// <summary>In phieu kho: DocType = po | grn | transfer | stocktake (kiem ke kem phieu dieu chinh).</summary>
public record PrintKhoDocQuery(string DocType, string Id) : IRequest<Result<KhoExportFile>>;

public class PrintKhoDocHandler : IRequestHandler<PrintKhoDocQuery, Result<KhoExportFile>>
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private readonly IMediator _mediator;
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IKhoDocPdfBuilder _builder;

    public PrintKhoDocHandler(IMediator mediator, IDapperConnectionFactory db, ICurrentUser user, IKhoDocPdfBuilder builder)
    { _mediator = mediator; _db = db; _user = user; _builder = builder; }

    public async Task<Result<KhoExportFile>> Handle(PrintKhoDocQuery q, CancellationToken ct)
    {
        KhoPrintDocument doc;
        switch (q.DocType)
        {
            case KhoPrintDocTypes.Po:
            {
                var r = await _mediator.Send(new GetPoDetailQuery(q.Id), ct);
                if (!r.IsSuccess) return Fail(r);
                doc = FromPo(r.Value!);
                break;
            }
            case KhoPrintDocTypes.Grn:
            {
                var r = await _mediator.Send(new GetGrnDetailQuery(q.Id), ct);
                if (!r.IsSuccess) return Fail(r);
                doc = FromGrn(r.Value!);
                break;
            }
            case KhoPrintDocTypes.Transfer:
            {
                var r = await _mediator.Send(new GetWhTransferQuery(q.Id), ct);
                if (!r.IsSuccess) return Fail(r);
                doc = FromTransfer(r.Value!);
                break;
            }
            case KhoPrintDocTypes.Stocktake:
            {
                var r = await _mediator.Send(new GetStocktakeQuery(q.Id), ct);
                if (!r.IsSuccess) return Fail(r);
                doc = FromStocktake(r.Value!);
                break;
            }
            default:
                return Result<KhoExportFile>.Failure("KHO_PRINT_TYPE_INVALID", "Loại phiếu in không hợp lệ.");
        }

        using (var conn = _db.CreateConnection())
            doc.Letterhead = await KhoLetterhead.LoadAsync(conn, _user.TenantId!.Value);

        var name = $"{q.DocType}-{Slug(doc.DocNo ?? q.Id)}.pdf";
        return Result<KhoExportFile>.Success(new KhoExportFile(_builder.Build(doc), "application/pdf", name));
    }

    private static Result<KhoExportFile> Fail<T>(Result<T> r) => Result<KhoExportFile>.Failure(r.ErrorCode!, r.ErrorMessage!);

    private static string Slug(string s) => new(s.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '-').ToArray());
    private static string D(DateOnly? d) => d?.ToString("dd/MM/yyyy") ?? "";
    private static string Dt(DateTime? d) => d.HasValue ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "";
    private static string Money(decimal v) => v.ToString("#,##0", Vi) + " đ";
    private static KeyValuePair<string, string> M(string k, string? v) => new(k, v ?? "");

    private static string StatusLabel(string s) => s.ToUpperInvariant() switch
    {
        "DRAFT" => "Dự thảo",
        "PENDING" or "PENDING_APPROVAL" or "SUBMITTED" => "Chờ duyệt",
        "APPROVED" => "Đã duyệt",
        "REJECTED" => "Từ chối",
        "SENT" => "Đã gửi NCC",
        "CANCELLED" => "Đã hủy",
        "IN_TRANSIT" or "SHIPPED" => "Đang chuyển",
        "RECEIVED" => "Đã nhận",
        "COMPLETED" => "Hoàn tất",
        _ => s,
    };

    private static KhoColumn C(string key, string label, bool numeric = false) => new(key, label, numeric);

    internal static KhoPrintDocument FromPo(PoDetailDto p)
    {
        var doc = new KhoPrintDocument
        {
            Title = "ĐƠN ĐẶT HÀNG",
            DocNo = p.OrderNo,
            Meta =
            {
                M("Số phiếu", p.OrderNo), M("Trạng thái", StatusLabel(p.Status)),
                M("Nhà cung cấp", p.SupplierName), M("Kho nhận", p.WarehouseCode),
                M("Số hợp đồng", p.ContractNo), M("Ngày giao dự kiến", D(p.ExpectedDelivery)),
                M("Người lập", p.MakerName), M("Ngày lập", Dt(p.CreatedAt)),
                M("Người duyệt", p.ApprovedByName), M("Ngày duyệt", Dt(p.ApprovedAt)),
            },
            Columns = { C("stt", "STT", true), C("drug_code", "Mã hàng"), C("drug_name", "Tên hàng"), C("unit", "ĐVT"),
                        C("qty", "Số lượng", true), C("price", "Đơn giá", true), C("amount", "Thành tiền", true) },
            Note = p.Note,
            Signatures = { "Người lập", "Kế toán", "Thủ trưởng đơn vị" },
        };
        var i = 0;
        foreach (var l in p.Items)
            doc.Rows.Add(new() { ["stt"] = ++i, ["drug_code"] = l.DrugCode, ["drug_name"] = l.DrugName, ["unit"] = l.PackUnit ?? l.Unit,
                ["qty"] = l.QuantityOrdered, ["price"] = l.UnitPrice, ["amount"] = l.Amount });
        doc.Totals = new() { ["drug_name"] = "Tổng cộng", ["amount"] = p.TotalAmount };
        return doc;
    }

    internal static KhoPrintDocument FromGrn(GrnDetailDto g)
    {
        var doc = new KhoPrintDocument
        {
            Title = "PHIẾU NHẬP KHO",
            DocNo = g.GrnNo,
            Meta =
            {
                M("Số phiếu", g.GrnNo), M("Trạng thái", StatusLabel(g.Status)),
                M("Nhà cung cấp", g.SupplierName), M("Kho nhập", g.WarehouseCode),
                M("Theo đơn đặt hàng", g.PoNo ?? (string.IsNullOrEmpty(g.OutsidePoReason) ? "" : $"Ngoài PO: {g.OutsidePoReason}")),
                M("Ngày nhập", D(g.ReceivedDate)),
                M("Hóa đơn", string.Join(" / ", new[] { g.InvoiceSeries, g.InvoiceNo }.Where(x => !string.IsNullOrWhiteSpace(x)))),
                M("Ngày hóa đơn", D(g.InvoiceDate)),
                M("Người lập", g.MakerName), M("Người duyệt", g.ApprovedByName),
            },
            Columns = { C("stt", "STT", true), C("drug_name", "Tên hàng"), C("unit", "ĐVT"), C("lot", "Số lô"), C("exp", "HSD"),
                        C("qty", "SL", true), C("price", "Đơn giá", true), C("vat", "VAT %", true), C("total", "Thành tiền", true) },
            Note = g.Note,
            Signatures = { "Người lập", "Thủ kho", "Kế toán", "Người giao hàng" },
        };
        foreach (var l in g.Items)
            doc.Rows.Add(new() { ["stt"] = l.LineNo, ["drug_name"] = l.DrugName, ["unit"] = l.UnitKind == "BASE" ? l.Unit : (l.PackUnit ?? l.Unit),
                ["lot"] = l.LotNo, ["exp"] = D(l.ExpiryDate), ["qty"] = l.Quantity, ["price"] = l.UnitPrice, ["vat"] = l.VatPercent, ["total"] = l.TotalAmount });
        doc.Totals = new() { ["drug_name"] = $"Tiền hàng {Money(g.Amount)} · VAT {Money(g.VatAmount)}", ["total"] = g.TotalAmount };
        return doc;
    }

    internal static KhoPrintDocument FromTransfer(WhTransferDetailDto t)
    {
        var doc = new KhoPrintDocument
        {
            Title = "PHIẾU CHUYỂN KHO",
            DocNo = t.TransferNo,
            Meta =
            {
                M("Số phiếu", t.TransferNo), M("Trạng thái", StatusLabel(t.Status)),
                M("Kho xuất", t.FromLabel ?? t.FromWarehouseCode), M("Kho nhận", t.ToLabel ?? t.ToWarehouseCode),
                M("Theo yêu cầu", t.RequestNo), M("Lý do", t.Reason),
                M("Người lập", t.MakerName), M("Người duyệt", t.ApprovedByName),
                M("Ngày xuất", Dt(t.ShippedAt)), M("Người nhận", t.ReceivedByName),
            },
            Columns = { C("stt", "STT", true), C("drug_code", "Mã hàng"), C("drug_name", "Tên hàng"), C("unit", "ĐVT"),
                        C("lot", "Số lô"), C("exp", "HSD"), C("qty", "SL chuyển", true), C("received", "SL nhận", true) },
            Note = t.ReceiveNote,
            Signatures = { "Người lập", "Thủ kho xuất", "Người vận chuyển", "Thủ kho nhận" },
        };
        var i = 0;
        foreach (var l in t.Items)
            doc.Rows.Add(new() { ["stt"] = ++i, ["drug_code"] = l.DrugCode, ["drug_name"] = l.DrugName, ["unit"] = l.Unit,
                ["lot"] = l.LotNo, ["exp"] = D(l.ExpiryDate), ["qty"] = l.Quantity, ["received"] = t.ReceivedAt.HasValue ? l.QtyReceived : null });
        doc.Totals = new() { ["drug_name"] = "Tổng cộng", ["qty"] = t.Items.Sum(x => x.Quantity) };
        return doc;
    }

    internal static KhoPrintDocument FromStocktake(StocktakeDetailDto s)
    {
        var doc = new KhoPrintDocument
        {
            Title = string.IsNullOrEmpty(s.AdjustNo) ? "PHIẾU KIỂM KÊ KHO" : "PHIẾU KIỂM KÊ VÀ ĐIỀU CHỈNH TỒN",
            DocNo = s.Code,
            Meta =
            {
                M("Số phiếu kiểm kê", s.Code), M("Phiếu điều chỉnh", s.AdjustNo),
                M("Kho", s.WarehouseName ?? s.WarehouseCode), M("Ngày kiểm kê", s.StocktakeDate.ToString("dd/MM/yyyy")),
                M("Trạng thái", StatusLabel(s.Status)), M("Dòng lệch", $"{s.DiffLines}/{s.LineCount}"),
                M("Người lập", s.MakerName), M("Người duyệt", s.ApprovedByName),
            },
            Columns = { C("stt", "STT", true), C("drug_code", "Mã hàng"), C("drug_name", "Tên hàng"), C("unit", "ĐVT"),
                        C("lot", "Số lô"), C("exp", "HSD"), C("system", "Tồn sổ", true), C("counted", "Thực đếm", true),
                        C("diff", "Chênh lệch", true), C("reason", "Lý do") },
            Note = s.Note,
            Signatures = { "Người kiểm kê", "Thủ kho", "Kế toán", "Thủ trưởng đơn vị" },
        };
        var i = 0;
        foreach (var l in s.Items)
            doc.Rows.Add(new() { ["stt"] = ++i, ["drug_code"] = l.DrugCode, ["drug_name"] = l.DrugName, ["unit"] = l.Unit,
                ["lot"] = l.LotNo, ["exp"] = D(l.ExpiryDate), ["system"] = l.SystemQty, ["counted"] = l.CountedQty,
                ["diff"] = l.Difference, ["reason"] = l.Reason });
        doc.Totals = new() { ["drug_name"] = $"Giá trị chênh lệch: {Money(s.DiffValue)}" };
        return doc;
    }
}
