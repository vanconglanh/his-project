using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Reports;
using ProDiabHis.Application.LegalEntities;

namespace ProDiabHis.Application.Tenants;

/// <summary>Lay thong tin letterhead cua tenant hien tai de in len PDF bao cao.</summary>
public record GetLetterheadQuery : IRequest<Result<LetterheadDto>>;

public class GetLetterheadQueryHandler : IRequestHandler<GetLetterheadQuery, Result<LetterheadDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenantProvider;
    private readonly IBranchProvider _branch;

    public GetLetterheadQueryHandler(IDapperConnectionFactory db, ITenantProvider tenantProvider, IBranchProvider branch)
    {
        _db = db;
        _tenantProvider = tenantProvider;
        _branch = branch;
    }

    public async Task<Result<LetterheadDto>> Handle(GetLetterheadQuery req, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        // Ten cong ty / MST / dia chi / CSKCB lay theo phap nhan cua chi nhanh dang lam viec (fallback tenant).
        var dto = await LegalEntityResolver.LoadLetterheadAsync(conn, _tenantProvider.TenantId,
            _branch.BranchId > 0 ? _branch.BranchId : null);
        if (dto is null)
            return Result<LetterheadDto>.Failure("TENANT_NOT_FOUND", "Không tìm thấy thông tin phòng khám");
        return Result<LetterheadDto>.Success(dto);
    }
}
