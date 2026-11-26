using ProDiabHis.Application.EMR;
using ProDiabHis.Application.Printing;
using ProDiabHis.Infrastructure.EMR;
using UglyToad.PdfPig;
using Xunit;

namespace ProDiabHis.UnitTests.Printing;

/// <summary>HIS-041 / HIS-042: phieu chi dinh va don thuoc A4.</summary>
public class DiabPrintTests
{
    private static readonly OutpatientPrintHeader Header = new(OutpatientPrintRules.Line1,
        "Phòng khám nội tổng hợp thuộc chi nhánh Quận 2", OutpatientPrintRules.Line3, "114 Đ. 51, Phường Bình Trưng, Thành phố Hồ Chí Minh", null);

    private static readonly DiabPrintPatient Patient = new("DIAB2611200004", "Nguyễn Thị Lan", "FEMALE", new DateOnly(1978, 9, 20), false,
        "Kinh", "Việt Nam", "Nhân viên văn phòng", "0901 234 567", "lan.nguyen@email.com", "25 Nguyễn Huệ, P. Bến Nghé, Q.1, TP.HCM");

    private const string Dx = "Đái tháo đường típ 2 (E11); Tăng huyết áp (I10); Rối loạn lipid máu (E78)";

    private static DiabOrderPrint Orders(params DiabOrderLine[] lines) =>
        new(Header, Patient, new DateTime(2026, 10, 27, 9, 0, 0), Dx, lines, "Trần Minh Khang");

    private static DiabRxLine Drug(string name, string? generic, decimal qty, decimal am = 1, decimal pm = 0, string usage = "Uống sau bữa ăn") =>
        new(name, generic, null, qty, "Viên", "Viên", 30, am, 0, 0, pm, usage, false);

    private static DiabRxPrint Rx(IReadOnlyList<DiabRxLine> lines, string? allergy = null, DiabRxFollowUp? fu = null, string? advice = null) =>
        new(Header, Patient, new DateTime(2026, 10, 27, 9, 0, 0), "120/80", "78", "36,8", "62", Dx, allergy, lines, fu, advice, "Trần Minh Khang");

    private static readonly DiabOrderLine[] Seven =
    {
        new(DiabPrintRules.Lab, "Xét nghiệm HbA1c", 1), new(DiabPrintRules.Lab, "Đường huyết lúc đói", 1),
        new(DiabPrintRules.Lab, "Lipid máu (CHOL, TG, HDL-C, LDL-C)", 1), new(DiabPrintRules.Lab, "Chức năng thận (Creatinin, eGFR)", 1),
        new(DiabPrintRules.Imaging, "Siêu âm bụng tổng quát", 1, "Ưu tiên · Có thuốc cản quang"),
        new(DiabPrintRules.Functional, "Đo điện tim (ECG)", 1), new(DiabPrintRules.Functional, "Khám đáy mắt", 1),
    };

    private static List<string> Pages(byte[] pdf, string? dump = null)
    {
        if (Environment.GetEnvironmentVariable("PRINT_DUMP") is { Length: > 0 } dir && dump is not null)
            File.WriteAllBytes(Path.Combine(dir, dump + ".pdf"), pdf);
        using var doc = PdfDocument.Open(pdf);
        return doc.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))).ToList();
    }

    private static readonly QuestPdfDiabPrintBuilder Builder = new();

    [Fact]
    public async Task PhieuChiDinh_7DichVu3Nhom_1Trang_SttLienTuc()
    {
        // Thu tu dau vao lon xon: ban in van theo XN -> CDHA -> TDCN
        var p = Pages(await Builder.BuildOrdersAsync(Orders(Seven.Reverse().ToArray())), "orders7");
        var t = Assert.Single(p);
        var pos = new[] { DiabPrintRules.Lab, DiabPrintRules.Imaging, DiabPrintRules.Functional }.Select(x => t.IndexOf(x, StringComparison.Ordinal)).ToList();
        Assert.True(pos[0] > 0 && pos[0] < pos[1] && pos[1] < pos[2]);
        for (var i = 1; i <= 7; i++) Assert.Contains($"{i}. ", t);
        Assert.Contains("chỉ định: 7", t);
        Assert.Contains("0931 888 832", t);
        Assert.Contains("BS. Trần Minh Khang", t);
        Assert.DoesNotContain("Trang 1", t);
    }

    [Fact]
    public async Task PhieuChiDinh_ChiXetNghiem_ChiHienMotNhom()
    {
        var t = Pages(await Builder.BuildOrdersAsync(Orders(Seven[0], Seven[1])))[0];
        Assert.Contains(DiabPrintRules.Lab, t);
        Assert.DoesNotContain(DiabPrintRules.Imaging, t);
        Assert.DoesNotContain(DiabPrintRules.Functional, t);
    }

    [Fact]
    public async Task PhieuChiDinh_40DichVu_SangTrang2_LapDauTrangVaNhom()
    {
        var lines = Enumerable.Range(1, 40).Select(i => new DiabOrderLine(DiabPrintRules.Lab, $"Dịch vụ số {i}", 1)).ToArray();
        var p = Pages(await Builder.BuildOrdersAsync(Orders(lines)), "orders40");
        Assert.True(p.Count >= 2);
        Assert.Contains("NGUYỄN THỊ LAN · 20/09/1978 · DIAB2611200004", p[1]);
        Assert.Contains("PHIẾU CHỈ ĐỊNH", p[1]);
        Assert.Contains($"Trang 2/{p.Count}", p[1]);
        Assert.Contains("Người bệnh", p[^1]);
        Assert.Contains("Lưu ý", p[^1]);
        Assert.Contains("chỉ định: 40", p[^1]);
        for (var i = 1; i <= 40; i++) Assert.Single(p, x => System.Text.RegularExpressions.Regex.IsMatch(x, $@"Dịch vụ số {i}\b"));
    }

    [Fact]
    public async Task DonThuoc_3ThuocVa1QueThu_1Trang()
    {
        var p = Pages(await Builder.BuildPrescriptionAsync(Rx(new[]
        {
            Drug("Glucophage 500 mg", "Metformin Hydrochloride 500 mg", 60, 1, 1),
            Drug("Diamicron MR 30 mg", "Gliclazide 30 mg", 30, usage: "Uống trước bữa sáng"),
            Drug("Lipitor 10 mg", "Atorvastatin Calcium 10 mg", 30, 0, 1, "Uống buổi tối"),
            new DiabRxLine("Que thử đường huyết", null, null, 1, "Hộp", null, 30, 0, 0, 0, 0, "Đo đói và sau ăn 2 giờ", DiabPrintRules.IsSupply("Vật tư y tế", false)),
        }, null, new DiabRxFollowUp(28, new DateOnly(2026, 11, 24)), "Ăn đủ bữa, hạn chế đồ ngọt và nước có đường. Đi bộ nhẹ 30 phút mỗi ngày.") with { PrescriptionNo = "DT0001" }), "rx4");
        var t = Assert.Single(p);
        Assert.Contains("Số đơn: DT0001", t);
        Assert.Contains("GLUCOPHAGE 500 MG (Metformin Hydrochloride 500 mg) x 60 viên", t);
        Assert.Contains(DiabPrintRules.NoAllergy, t);
        Assert.Contains("36,8 °C", t);
        Assert.Contains("sau 4 tuần, ngày 24 / 11 / 2026 · hoặc khi có bất thường.", t);
        Assert.Contains("LỜI DẶN", t);
        var supply = t[t.IndexOf("QUE THỬ", StringComparison.Ordinal)..];
        Assert.DoesNotContain("ngày Sáng", supply);
        Assert.DoesNotContain("Sáng", supply);
        Assert.DoesNotContain("30 ngày", supply[..supply.IndexOf("Cách dùng", StringComparison.Ordinal)]);
    }

    [Fact]
    public async Task DonThuoc_DungKhiCan_4CotGachNgang_KhongTaiKhamLoiDanThiAn()
    {
        var t = Pages(await Builder.BuildPrescriptionAsync(Rx(new[]
        {
            new DiabRxLine("Paracetamol 500 mg", "Paracetamol", "500 mg", 10, "Viên", "Viên", 5, 0, 0, 0, 0, "Uống khi sốt trên 38,5 °C, tối đa 3 lần/ngày", false),
        }, "Penicillin")))[0];
        Assert.Contains("Sáng — Trưa — Chiều — Tối —", t);
        Assert.Contains("Penicillin", t);
        Assert.DoesNotContain(DiabPrintRules.NoAllergy, t);
        Assert.DoesNotContain("Tái khám", t);
        Assert.DoesNotContain("LỜI DẶN", t);
    }

    [Fact]
    public async Task DonThuoc_12Thuoc_SangTrang2()
    {
        var p = Pages(await Builder.BuildPrescriptionAsync(Rx(
            Enumerable.Range(1, 12).Select(i => Drug($"Thuốc {i}", $"Hoạt chất {i}", 30)).ToList(), null,
            new DiabRxFollowUp(30, new DateOnly(2026, 11, 26)), "Lời dặn dài")), "rx12");
        Assert.True(p.Count >= 2);
        Assert.Contains("NGUYỄN THỊ LAN · 20/09/1978 · DIAB2611200004", p[1]);
        Assert.Contains($"Trang 2/{p.Count}", p[1]);
        Assert.Contains("sau 30 ngày", p[^1]);
        Assert.Contains("Bác sĩ kê đơn", p[^1]);
    }

    [Fact]
    public async Task BenhNhanThieuDuLieu_AnNhan_KhongInGachNgang()
    {
        var bare = new DiabPrintPatient("", "Lê A", null, null, false, null, null, null, null, null, null);
        var t = Pages(await Builder.BuildOrdersAsync(Orders(Seven) with { Patient = bare, Diagnosis = null, DoctorName = null }))[0];
        foreach (var label in new[] { "Giới tính", "Ngày sinh", "Điện thoại", "Email", "Địa chỉ", "Chẩn đoán  ", "Mã khách hàng", "null", "—" })
            Assert.DoesNotContain(label, t);
    }

    [Theory]
    [InlineData("LAB", DiabPrintRules.Lab)]
    [InlineData("XQ", DiabPrintRules.Imaging)]
    [InlineData("US", DiabPrintRules.Imaging)]
    [InlineData("ECG", DiabPrintRules.Functional)]
    [InlineData("OTHER", DiabPrintRules.Functional)]
    public void Category_TheoLoai(string group, string expected) => Assert.Equal(expected, DiabPrintRules.Category(group));

    [Fact]
    public void Rules()
    {
        Assert.Equal("Đái tháo đường (E11); Béo phì", DiabPrintRules.JoinDiagnoses(new[]
            { new OutpatientIcdLine("Đái tháo đường", "E11"), new OutpatientIcdLine("Đái tháo đường (E11)", null), new OutpatientIcdLine("Béo phì", null) }));
        Assert.Null(DiabPrintRules.JoinDiagnoses(Array.Empty<OutpatientIcdLine>()));
        Assert.Equal("Metformin 500 mg", DiabPrintRules.GenericText("Metformin", "500 mg"));
        Assert.Equal("Metformin 500mg", DiabPrintRules.GenericText("Metformin 500mg", "500 mg"));
        Assert.Equal("1,5 viên", DiabPrintRules.DoseText(1.5m, "Viên"));
        Assert.Equal("10 IU", DiabPrintRules.DoseText(10, "IU"));
        Assert.True(DiabPrintRules.IsSupply("Vật tư y tế", false));
        Assert.False(DiabPrintRules.IsSupply(null, false));          // khong chac la vat tu -> in nhu thuoc
        Assert.False(DiabPrintRules.IsSupply("Đái tháo đường", false));
        Assert.False(DiabPrintRules.IsSupply("Vật tư", true));
        Assert.Equal("Lipid máu (CHOL, TG)", DiabPrintRules.WithComponents("Lipid máu", " CHOL, TG "));
        Assert.Equal("Lipid máu (CHOL)", DiabPrintRules.WithComponents("Lipid máu (CHOL)", "CHOL, TG"));
        Assert.Equal("HbA1c", DiabPrintRules.WithComponents("HbA1c", null));
        Assert.True(ProDiabHis.Application.Pharmacy.Prescriptions.PrescriptionSignRules.HasDosageText("1 viên x 2 lần"));
        Assert.False(ProDiabHis.Application.Pharmacy.Prescriptions.PrescriptionSignRules.HasDosageText("0-0-0-0"));
    }
}
