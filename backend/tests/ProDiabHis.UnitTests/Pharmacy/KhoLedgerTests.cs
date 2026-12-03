using FluentAssertions;
using ProDiabHis.Application.Pharmacy.Kho;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

// K-502: xuat nhap ton phai khop so cai (ton dau + nhap - xuat = ton cuoi).
public class KhoLedgerTests
{
    private static readonly DateTime From = new(2026, 11, 1);
    private static readonly DateTime ToNext = new(2026, 11, 27);

    [Theory]
    [InlineData("IMPORT", 10, 10)]
    [InlineData("RETURN", 3, 3)]
    [InlineData("EXPORT", 4, -4)]   // phat thuoc ghi so duong
    [InlineData("EXPORT", -4, -4)]
    [InlineData("TRANSFER", 5, -5)]
    [InlineData("ADJUST", -2, -2)]
    [InlineData("ADJUST", 7, 7)]
    public void Signed_suy_dau_theo_loai(string type, decimal qty, decimal expected)
        => KhoLedger.Signed(type, qty).Should().Be(expected);

    [Fact]
    public void Xnt_tinh_nguoc_tu_ton_hien_tai_va_khop_so_cai()
    {
        var mv = new[]
        {
            new LedgerMovement(new DateTime(2026, 10, 20), "IMPORT", 100),   // truoc ky
            new LedgerMovement(new DateTime(2026, 11, 3), "IMPORT", 50),
            new LedgerMovement(new DateTime(2026, 11, 10), "EXPORT", 30),
            new LedgerMovement(new DateTime(2026, 11, 26, 23, 0, 0), "ADJUST", -5),
            new LedgerMovement(new DateTime(2026, 11, 28), "EXPORT", 20),    // sau ky
        };
        // ton hien tai = 100 + 50 - 30 - 5 - 20 = 95
        var f = KhoLedger.ComputeFromMovements(95, mv, From, ToNext);
        f.Opening.Should().Be(100);
        f.In.Should().Be(50);
        f.Out.Should().Be(35);
        f.Closing.Should().Be(115);
        (f.Opening + f.In - f.Out).Should().Be(f.Closing);
    }

    [Fact]
    public void Xnt_khong_co_bien_dong_thi_ton_dau_bang_ton_cuoi()
    {
        var f = KhoLedger.ComputeFromMovements(42, Array.Empty<LedgerMovement>(), From, ToNext);
        f.Should().Be(new XntFigures(42, 0, 0, 42));
    }

    [Fact]
    public void The_kho_so_du_luy_ke()
    {
        var lines = KhoLedger.BuildCard(10, new[]
        {
            new LedgerMovement(new DateTime(2026, 11, 5), "EXPORT", 4),
            new LedgerMovement(new DateTime(2026, 11, 2), "IMPORT", 20),
            new LedgerMovement(new DateTime(2026, 11, 6), "RETURN", 1),
        });
        lines.Select(l => l.Balance).Should().Equal(30, 26, 27);
        lines[1].Out.Should().Be(4);
        lines[0].In.Should().Be(20);
    }

    [Fact]
    public void Gop_theo_mat_hang_cong_cac_lo_va_bo_dong_rong()
    {
        var lines = new[]
        {
            new InOutLine("d1", "TH001", "Metformin", "Viên", "THUOC", "L1", null, new XntFigures(10, 5, 3, 12), 1000, ""),
            new InOutLine("d1", "TH001", "Metformin", "Viên", "THUOC", "L2", null, new XntFigures(0, 8, 0, 8), 1500, ""),
            new InOutLine("d2", "TH002", "Gliclazide", "Viên", "THUOC", "L3", null, new XntFigures(0, 0, 0, 0), 900, ""),
        };
        var byDrug = KhoInOutAggregator.Aggregate(lines, byLot: false);
        byDrug.Should().HaveCount(1);
        byDrug[0].Figures.Should().Be(new XntFigures(10, 13, 3, 20));
        byDrug[0].Amount.Should().Be(12 * 1000 + 8 * 1500);
        byDrug[0].UnitCost.Should().Be(1200);

        KhoInOutAggregator.Aggregate(lines, byLot: true).Should().HaveCount(2);
    }

    [Theory]
    [InlineData(102, 3, "Hộp", "Viên", "34 hộp")]
    [InlineData(101, 3, "Hộp", "Viên", "33 hộp 2 viên")]
    [InlineData(2, 3, "Hộp", "Viên", "2 viên")]
    [InlineData(15, 1, null, "Lọ", "15 lọ")]
    public void Ton_theo_quy_cach(decimal qty, int factor, string? pack, string unit, string expected)
        => KhoLedger.FormatPack(qty, factor, pack, unit).Should().Be(expected);

    [Theory]
    [InlineData(10, -1, false, "QUA_HAN")]
    [InlineData(0, 100, false, "HET_HANG")]
    [InlineData(5, 60, false, "SAP_HET_HAN")]
    [InlineData(5, 61, true, "TON_THAP")]
    [InlineData(5, 61, false, "CO_HANG")]
    public void Tinh_trang_lo(decimal qty, int days, bool low, string expected)
        => KhoLedger.Status(qty, days, low).Should().Be(expected);
}
