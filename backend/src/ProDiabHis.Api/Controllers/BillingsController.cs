using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Billing;
using Microsoft.Extensions.Configuration;

namespace ProDiabHis.Api.Controllers;

[ApiController]
[Route("api/v1/billings")]
[Authorize]
public class BillingsController : ControllerBase
{
    private readonly IMediator _mediator;
    public BillingsController(IMediator mediator) => _mediator = mediator;

    // GET /api/v1/billings
    [HttpGet]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] string? patient_id,
        [FromQuery] string? encounter_id,
        [FromQuery] DateOnly? from_date,
        [FromQuery] DateOnly? to_date,
        [FromQuery] string? payer,
        [FromQuery] int page = 1,
        [FromQuery] int page_size = 20,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new ListBillingsQuery(
            status,
            Guid.TryParse(patient_id, out var pid) ? pid : null,
            Guid.TryParse(encounter_id, out var eid) ? eid : null,
            from_date, to_date, payer, page, Math.Min(page_size, 100)), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        var paged = result.Value!;
        return Ok(new { data = paged.Items, meta = new { page = paged.Page, page_size = paged.PageSize, total = paged.Total } });
    }

    /// <summary>BUG-F01: hang cho thu ngan - luot kham co dich vu (CLS/thuoc) nhung chua lap hoa don</summary>
    // GET /api/v1/billings/pending-encounters
    [HttpGet("pending-encounters")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> PendingEncounters(
        [FromQuery] int? branch_id,
        [FromQuery] DateOnly? date,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new ListPendingEncountersQuery(branch_id, date), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        var v = result.Value!;
        return Ok(new
        {
            data = v.Data.Select(x => new
            {
                encounter_id = x.EncounterId,
                patient_code = x.PatientCode,
                patient_name = x.PatientName,
                doctor_name = x.DoctorName,
                has_exam = x.HasExam,
                has_lab = x.HasLab,
                has_rad = x.HasRad,
                has_drug = x.HasDrug,
                estimated_total = x.EstimatedTotal,
                created_at = x.CreatedAt
            }),
            meta = new { total = v.Total }
        });
    }

    // POST /api/v1/billings
    [HttpPost]
    [RequirePermission("billing.create")]
    public async Task<IActionResult> Create([FromBody] CreateBillingRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new CreateBillingCommand(request), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        return StatusCode(201, new { data = result.Value });
    }

    // GET /api/v1/billings/{id}
    [HttpGet("{id:guid}")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetBillingQuery(id), ct);
        if (!result.IsSuccess) return NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }

    // PUT /api/v1/billings/{id}
    [HttpPut("{id:guid}")]
    [RequirePermission("billing.update")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateBillingRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new UpdateBillingCommand(id, request), ct);
        if (!result.IsSuccess)
        {
            if (result.ErrorCode == "BILLING_ALREADY_FINALIZED")
                return Conflict(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
            return NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return Ok(new { data = result.Value });
    }

    // POST /api/v1/billings/{id}/items
    [HttpPost("{id:guid}/items")]
    [RequirePermission("billing.update")]
    public async Task<IActionResult> AddItem(Guid id, [FromBody] BillingItemUpsertRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new AddBillingItemCommand(id, request), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        return StatusCode(201, new { data = result.Value });
    }

    // DELETE /api/v1/billings/items/{itemId}
    [HttpDelete("items/{itemId:guid}")]
    [RequirePermission("billing.update")]
    public async Task<IActionResult> DeleteItem(Guid itemId, CancellationToken ct)
    {
        var result = await _mediator.Send(new DeleteBillingItemCommand(itemId), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        return NoContent();
    }

    /// <summary>Thu ngan dieu chinh dong phi kham (doi loai kham / sua don gia / giam gia %) kem ly do.</summary>
    // POST /api/v1/billings/{id}/exam-fee/adjust
    [HttpPost("{id:guid}/exam-fee/adjust")]
    [RequirePermission("billing.update")]
    public async Task<IActionResult> AdjustExamFee(Guid id, [FromBody] AdjustExamFeeRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new AdjustExamFeeCommand(id, request), ct);
        if (!result.IsSuccess)
        {
            var body = new { error = new { code = result.ErrorCode, message = result.ErrorMessage } };
            return result.ErrorCode switch
            {
                "BILLING_NOT_FOUND" or "EXAM_FEE_NOT_FOUND" or "SERVICE_NOT_FOUND" => NotFound(body),
                "BILLING_ALREADY_FINALIZED" => Conflict(body),
                _ => BadRequest(body)
            };
        }
        return Ok(new { data = result.Value });
    }

    /// <summary>Thu ngân giảm giá (% hoặc số tiền) / miễn phí / bỏ giảm 1 dòng hoá đơn nháp, bắt buộc lý do (ghi audit).</summary>
    // POST /api/v1/billings/{id}/items/{itemId}/adjust
    [HttpPost("{id:guid}/items/{itemId:guid}/adjust")]
    [RequirePermission("billing.discount")] // HIS-014: quyen rieng cho thu ngan (migration 9255)
    public async Task<IActionResult> AdjustItem(Guid id, Guid itemId, [FromBody] AdjustBillingItemRequest request, CancellationToken ct)
        => DiscountResult(await _mediator.Send(new AdjustBillingItemCommand(id, itemId, request), ct));

    /// <summary>Thu ngân giảm giá theo nhóm danh mục (EXAM/SERVICE/LAB/RAD/DRUG), % hoặc số tiền chia theo tỷ lệ.</summary>
    // POST /api/v1/billings/{id}/discount-group
    [HttpPost("{id:guid}/discount-group")]
    [RequirePermission("billing.discount")]
    public async Task<IActionResult> DiscountGroup(Guid id, [FromBody] DiscountBillingGroupRequest request, CancellationToken ct)
        => DiscountResult(await _mediator.Send(new DiscountBillingGroupCommand(id, request), ct));

    private IActionResult DiscountResult(ProDiabHis.Application.Common.Result<BillingResponse> result)
    {
        if (result.IsSuccess) return Ok(new { data = result.Value });
        var body = new { error = new { code = result.ErrorCode, message = result.ErrorMessage } };
        return result.ErrorCode switch
        {
            "BILLING_NOT_FOUND" or "ITEM_NOT_FOUND" => NotFound(body),
            "BILLING_ALREADY_FINALIZED" => Conflict(body),
            _ => BadRequest(body),
        };
    }

    // POST /api/v1/billings/{id}/finalize
    [HttpPost("{id:guid}/finalize")]
    [RequirePermission("billing.finalize")]
    public async Task<IActionResult> Finalize(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new FinalizeBillingCommand(id), ct);
        if (!result.IsSuccess)
        {
            // BM-37 (Lark Bug-Feedback): FE truoc day catch loi finalize khong doc result.ErrorCode
            // nen luon hien toast chung "Khong the xac nhan hoa don" du BE tra ve 3 ly do khac nhau
            // (khong tim thay/da finalize/da huy). BILLING_NOT_FOUND truoc day dung Problem() -
            // response khong co field "error.code" nhu quy uoc chung cua API nen FE khong the doc
            // duoc ly do that su. Doi sang envelope chuan { error: { code, message } } cho ca 3 case.
            if (result.ErrorCode == "BILLING_NOT_FOUND")
                return NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
            if (result.ErrorCode is "BILLING_ALREADY_FINALIZED" or "BILLING_VOID")
                return Conflict(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
            return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return Ok(new { data = result.Value });
    }

    // POST /api/v1/billings/{id}/void
    [HttpPost("{id:guid}/void")]
    [RequirePermission("billing.void")]
    public async Task<IActionResult> Void(Guid id, [FromBody] VoidBillingRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new VoidBillingCommand(id, request), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        return Ok(new { data = result.Value });
    }

    // GET /api/v1/billings/{id}/preview
    [HttpGet("{id:guid}/preview")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> Preview(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetBillingQuery(id), ct);
        if (!result.IsSuccess) return NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }

    // GET /api/v1/billings/{id}/pdf
    [HttpGet("{id:guid}/pdf")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> ExportPdf(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new ExportBillingPdfQuery(id), ct);
        if (!result.IsSuccess) return NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return File(result.Value!, "application/pdf", $"billing-{id}.pdf");
    }

    // POST /api/v1/billings/{id}/apply-bhyt
    [HttpPost("{id:guid}/apply-bhyt")]
    [RequirePermission("billing.apply_bhyt")]
    public async Task<IActionResult> ApplyBhyt(Guid id, [FromBody] ApplyBhytRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new ApplyBhytCommand(id, request), ct);
        if (!result.IsSuccess)
        {
            if (result.ErrorCode == "BILLING_INVALID_BHYT")
                return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
            return Problem(result.ErrorMessage, statusCode: 400);
        }
        return Ok(new { data = result.Value });
    }

    /// <summary>BM-95: thu ngan nhap ma voucher de giam gia hoa don nhap (DRAFT). Dung quyen billing.update.</summary>
    // POST /api/v1/billings/{id}/apply-voucher
    [HttpPost("{id:guid}/apply-voucher")]
    [RequirePermission("billing.update")]
    public async Task<IActionResult> ApplyVoucher(Guid id, [FromBody] ApplyVoucherRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new ApplyVoucherCommand(id, request), ct);
        if (!result.IsSuccess)
        {
            var body = new { error = new { code = result.ErrorCode, message = result.ErrorMessage } };
            return result.ErrorCode switch
            {
                "BILLING_NOT_FOUND" or "VOUCHER_NOT_FOUND" => NotFound(body),
                "BILLING_ALREADY_FINALIZED" or "VOUCHER_ALREADY_APPLIED" => Conflict(body),
                _ => BadRequest(body)
            };
        }
        return Ok(new { data = result.Value });
    }

    // GET /api/v1/billings/encounter/{encounterId}
    [HttpGet("encounter/{encounterId:guid}")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> GetByEncounter(Guid encounterId, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetBillingByEncounterQuery(encounterId), ct);
        if (!result.IsSuccess) return Problem(result.ErrorMessage, statusCode: 400);
        return Ok(new { data = result.Value });
    }

    /// <summary>FR-911 H-9: sinh QR VietQR DONG theo tong phai thu that su cua hoa don (server tinh
    /// so tien, khong nhan tu client). Tra loi ro rang neu chua cau hinh tai khoan nhan tien.</summary>
    // POST /api/v1/billings/{id}/qr-dynamic
    [HttpPost("{id:guid}/qr-dynamic")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> GenerateDynamicQr(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new ProDiabHis.Application.Billing.GenerateDynamicBillingQrCommand(id), ct);
        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                "BILLING_NOT_FOUND" => NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                "BANK_ACCOUNT_NOT_CONFIGURED" => UnprocessableEntity(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                "BILLING_VOID" or "BILLING_NO_AMOUNT_DUE" => Conflict(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                _ => Problem(result.ErrorMessage, statusCode: 400)
            };
        }
        return Ok(new { data = result.Value });
    }

    /// <summary>In hoa don A5 (PDF) + archive vao MinIO + ghi audit log</summary>
    // POST /api/v1/billings/{id}/print
    [HttpPost("{id:guid}/print")]
    [RequirePermission("billing.print")]
    public async Task<IActionResult> Print(Guid id, [FromBody] PrintBillingRequest? request, CancellationToken ct)
    {
        var req = request ?? new PrintBillingRequest();
        var result = await _mediator.Send(new PrintBillingCommand(id, req), ct);

        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                "BILLING_NOT_FOUND" => NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                "BILLING_NOT_FINALIZED" => Conflict(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                _ => Problem(result.ErrorMessage, statusCode: 400)
            };
        }

        var value = result.Value!;
        Response.Headers["Content-Disposition"] = $"inline; filename=\"invoice-{value.InvoiceNo}.pdf\"";
        Response.Headers["X-Invoice-Archived-Url"] = value.ArchivedUrl;
        return File(value.PdfBytes, "application/pdf");
    }

    /// <summary>BM-126: In PHIEU THU TAM (A5 PDF) theo hoa don — khong can giao dich, khong chan DRAFT.</summary>
    // POST /api/v1/billings/{id}/provisional-receipt
    [HttpPost("{id:guid}/provisional-receipt")]
    [RequirePermission("cashier.print_receipt")]
    public async Task<IActionResult> PrintProvisionalReceipt(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new PrintProvisionalReceiptCommand(id), ct);
        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                "BILLING_NOT_FOUND" => NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                _ => Problem(result.ErrorMessage, statusCode: 400)
            };
        }
        var value = result.Value!;
        Response.Headers["Content-Disposition"] = $"inline; filename=\"provisional-{value.ReceiptNo}.pdf\"";
        return File(value.PdfBytes, "application/pdf");
    }

    /// <summary>In BANG KE CHI PHI (A5 PDF) theo hoa don.</summary>
    // POST /api/v1/billings/{id}/cost-statement
    [HttpPost("{id:guid}/cost-statement")]
    [RequirePermission("cashier.print_receipt")]
    public async Task<IActionResult> PrintCostStatement(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new PrintCostStatementCommand(id), ct);
        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                "BILLING_NOT_FOUND" => NotFound(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }),
                _ => Problem(result.ErrorMessage, statusCode: 400)
            };
        }
        var value = result.Value!;
        Response.Headers["Content-Disposition"] = $"inline; filename=\"cost-statement-{value.ReceiptNo}.pdf\"";
        return File(value.PdfBytes, "application/pdf");
    }

    // K-404/K-405: dong ke don (nhom Thuoc/TPCN) cua luot kham kem nhan kho + tong chi tinh dong dang thu
    // GET /api/v1/billings/encounters/{encounterId}/rx-charges
    [HttpGet("encounters/{encounterId}/rx-charges")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> RxCharges(string encounterId, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetEncounterRxChargesQuery(encounterId), ct);
        if (!result.IsSuccess) return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }

    // PUT /api/v1/billings/encounters/{encounterId}/rx-charges — Khong thu / Thu lai theo dong (item_ids) hoac theo nhom (group)
    [HttpPut("encounters/{encounterId}/rx-charges")]
    [RequirePermission("billing.update")]
    public async Task<IActionResult> SetRxCharge(string encounterId, [FromBody] SetRxChargeRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new SetEncounterRxChargeCommand(encounterId, request), ct);
        if (!result.IsSuccess) return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }

    // K-404/K-405: hoa don gop 4 nhom (Phi kham, Chi dinh, Thuoc, TPCN) truoc khi lap hoa don
    // GET /api/v1/billings/encounters/{encounterId}/invoice-preview
    [HttpGet("encounters/{encounterId}/invoice-preview")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> InvoicePreview(string encounterId, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetEncounterInvoicePreviewQuery(encounterId), ct);
        if (!result.IsSuccess) return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }

    // K-405: nhan "Chua thanh toan" o benh an / luot kham
    // GET /api/v1/billings/encounters/{encounterId}/payment-status
    [HttpGet("encounters/{encounterId}/payment-status")]
    [RequirePermission("billing.read")]
    public async Task<IActionResult> PaymentStatus(string encounterId, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetEncounterPaymentStatusQuery(encounterId), ct);
        if (!result.IsSuccess) return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }

    // K-407: POST /api/v1/billings/retail — Ban le TPCN: gio hang theo quy cach -> hoa don nhap
    [HttpPost("retail")]
    [RequirePermission("billing.create")]
    public async Task<IActionResult> RetailCheckout([FromBody] RetailCheckoutRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new RetailCheckoutCommand(request), ct);
        if (!result.IsSuccess) return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return Ok(new { data = result.Value });
    }
}
