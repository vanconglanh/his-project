using FluentAssertions;
using ProDiabHis.Application.Pharmacy.StockTransfers;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

/// <summary>Kho 27/11/2026: chi Duoc si (khong kiem admin) bi gioi han theo kho duoc gan.</summary>
public class WarehouseStaffScopeTests
{
    [Theory]
    [InlineData(new[] { "duoc_si" }, true)]
    [InlineData(new[] { "DUOC_SI" }, true)]
    [InlineData(new[] { "duoc_si", "admin" }, false)]
    [InlineData(new[] { "duoc_si", "tenant_admin" }, false)]
    [InlineData(new[] { "admin" }, false)]
    [InlineData(new[] { "bac_si" }, false)]
    [InlineData(new string[0], false)]
    public void ChiGioiHanDuocSi(string[] roles, bool expected)
        => WarehouseStaffScope.AppliesTo(roles).Should().Be(expected);
}
