using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Auth;

/// <summary>
/// Ghi 1 su kien phien (ly do dang xuat) do FE gui len. Dung de thong ke nguyen nhan nguoi dung
/// bi dang xuat (het thoi gian cho, tu bam, gia han loi...). Chi la nhat ky: loi ghi khong anh huong nguoi dung.
/// </summary>
public record SessionEventCommand(
    string Reason, string? Detail, string? PagePath,
    Guid? ClaimedUserId, int? ClaimedTenantId,
    string? UserAgent, string? IpAddress) : IRequest<Result<bool>>;

public static class SessionEventReasons
{
    public static readonly HashSet<string> All = new(StringComparer.Ordinal)
    {
        "IDLE_TIMEOUT", "USER_LOGOUT", "REFRESH_FAILED", "UNAUTHORIZED", "OTHER_TAB", "SSO", "OTHER"
    };
}

public class SessionEventHandler : IRequestHandler<SessionEventCommand, Result<bool>>
{
    private readonly IDapperConnectionFactory _dapper;
    private readonly ICurrentUser _user;

    public SessionEventHandler(IDapperConnectionFactory dapper, ICurrentUser user)
    {
        _dapper = dapper; _user = user;
    }

    public async Task<Result<bool>> Handle(SessionEventCommand cmd, CancellationToken ct)
    {
        var reason = SessionEventReasons.All.Contains(cmd.Reason) ? cmd.Reason : "OTHER";
        using var conn = _dapper.CreateConnection();

        // Uu tien danh tinh tu JWT con hieu luc; khi token da het han (ca REFRESH_FAILED) moi dung
        // user/tenant FE gui kem, va chi chap nhan neu user do thuc su thuoc tenant do.
        Guid? userId = _user.IsAuthenticated ? _user.UserId : null;
        int? tenantId = _user.IsAuthenticated ? _user.TenantId : null;
        if (userId is null && cmd.ClaimedUserId is not null && cmd.ClaimedTenantId is not null)
        {
            var ok = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_sec_users WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { id = cmd.ClaimedUserId.ToString(), tenantId = cmd.ClaimedTenantId });
            if (ok > 0) { userId = cmd.ClaimedUserId; tenantId = cmd.ClaimedTenantId; }
        }
        if (tenantId is null) return Result<bool>.Success(false);

        static string? Cut(string? s, int n) => string.IsNullOrEmpty(s) ? null : (s.Length <= n ? s : s[..n]);

        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_sec_session_events
                (tenant_id, user_id, event_type, reason, detail, page_path, user_agent, ip_address)
              VALUES (@tenantId, @userId, 'LOGOUT', @reason, @detail, @path, @ua, @ip)",
            new
            {
                tenantId, userId = userId?.ToString(), reason,
                detail = Cut(cmd.Detail, 500), path = Cut(cmd.PagePath, 300),
                ua = Cut(cmd.UserAgent, 300), ip = Cut(cmd.IpAddress, 64)
            });
        return Result<bool>.Success(true);
    }
}
