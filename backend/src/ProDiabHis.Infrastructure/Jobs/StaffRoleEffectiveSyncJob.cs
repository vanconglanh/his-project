using Microsoft.Extensions.Logging;
using ProDiabHis.Application.BranchAdmin;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Infrastructure.Jobs;

/// <summary>
/// Moi gio: dong bo hieu luc vai tro theo bang gan (ticket #35, review r1 B1) —
/// cap user_roles khi toi ngay bat dau, thu hoi khi qua ngay het hieu luc (khong go admin cuoi cung).
/// </summary>
public class StaffRoleEffectiveSyncJob
{
    private readonly IDapperConnectionFactory _db;
    private readonly ILogger<StaffRoleEffectiveSyncJob> _logger;

    public StaffRoleEffectiveSyncJob(IDapperConnectionFactory db, ILogger<StaffRoleEffectiveSyncJob> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task ExecuteAsync()
    {
        using var conn = _db.CreateConnection();
        var (granted, revoked, skipped) = await StaffRoleSync.SyncAsync(conn);
        _logger.LogInformation("StaffRoleEffectiveSyncJob: granted={Granted} revoked={Revoked} skipped_last_admin={Skipped}",
            granted, revoked, skipped);
    }
}
