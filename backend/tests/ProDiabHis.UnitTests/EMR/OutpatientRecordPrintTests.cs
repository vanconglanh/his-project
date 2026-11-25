using FluentAssertions;
using ProDiabHis.Application.EMR;
using ProDiabHis.Infrastructure.EMR;
using Xunit;

namespace ProDiabHis.UnitTests.EMR;

/// <summary>Ban in Benh an ngoai tru BV-01 dot 1: quy tac + render 2 trang / nhieu trang.</summary>
public class OutpatientRecordPrintTests
{
    [Theory]
    [InlineData("E11.9", "E119")]
    [InlineData("E11", "E11")]
    [InlineData("i10", "I10")]
    [InlineData("E11.65", "E116")]
    [InlineData(null, "")]
    public void IcdBoxes_bo_dau_cham_toi_da_4_ky_tu(string? input, string expected)
        => OutpatientPrintRules.IcdBoxes(input).Should().Be(expected);

    [Fact]
    public void OrganExam_gop_o_rieng_mau_beo_phi_theo_thu_tu()
    {
        var v = new Dictionary<string, string?> { ["kham_ho_hap"] = "Phổi trong", ["kham_tuan_hoan"] = "Tim đều", ["kham_tieu_hoa"] = " " };
        string? Get(string k) => v.GetValueOrDefault(k);

        OutpatientPrintRules.OrganExam(null, Get).Should().Be("Tuần hoàn: Tim đều\nHô hấp: Phổi trong");
        OutpatientPrintRules.OrganExam("Ô gộp", Get).Should().Be("Ô gộp\nTuần hoàn: Tim đều\nHô hấp: Phổi trong");
        OutpatientPrintRules.OrganExam("Ô gộp", _ => null).Should().Be("Ô gộp");
        OutpatientPrintRules.OrganExam(null, _ => null).Should().BeNull();
    }

    [Fact]
    public void Chi_mau_TT32_duoc_in_va_thieu_gioi_tinh_bi_liet_ke()
    {
        Bv01Fields.IsPrintable("AAAAAAAA-0004-0000-0000-000000000004").Should().BeTrue();
        Bv01Fields.IsPrintable("aaaaaaaa-0003-0000-0000-000000000003").Should().BeFalse();
        Bv01Fields.IsPrintable(null).Should().BeFalse();
        ProDiabHis.Infrastructure.Bhyt.BhytXmlGeneratorImpl.MissingGenderPatients(new[]
            { ("BN1", "A", "MALE"), ("BN2", "B", ""), ("BN2", "B", ""), ("", "C", "OTHER"), ("BN4", "D", "female") })
            .Should().Equal("BN2 - B", "C");
    }

    [Fact]
    public void BhytNgaySinh_chi_biet_nam_thi_ghi_yyyy()
    {
        var dob = new DateTime(1992, 1, 1);
        ProDiabHis.Infrastructure.Bhyt.BhytXmlGeneratorImpl.FormatNgaySinh(dob, true).Should().Be("1992");
        ProDiabHis.Infrastructure.Bhyt.BhytXmlGeneratorImpl.FormatNgaySinh(dob, false).Should().Be("1992-01-01");
        ProDiabHis.Infrastructure.Bhyt.BhytXmlGeneratorImpl.FormatNgaySinh(null, true).Should().Be("");

        // Qua serializer that: nam le khong bi hieu nham thanh ngay-gio
        string Xml(string ngaySinh) => new ProDiabHis.Infrastructure.Bhyt.BhytXmlSerializerImpl().Serialize(1, "PK", "202611",
            new[] { new ProDiabHis.Application.Bhyt.BhytExportItemData(1, 1, $"{{\"NgaySinh\":\"{ngaySinh}\"}}", "LK1", null, null, 0m) });
        Xml("1992").Should().Contain(">1992<");
        Xml("1992-01-01").Should().Contain(">19920101<");
    }

    [Fact]
    public void MissingRequiredFields_bao_tung_truong_va_gioi_tinh_OTHER()
    {
        var missing = OutpatientPrintRules.MissingRequiredFields("", null, " ", "OTHER");
        missing.Should().Equal("Họ và tên", "Ngày sinh", "Số điện thoại", "Giới tính (chọn Nam hoặc Nữ)");

        OutpatientPrintRules.MissingRequiredFields("A", new DateOnly(1980, 1, 1), "0901234567", "female")
            .Should().BeEmpty();
    }

    [Fact]
    public void HtmlToText_giu_xuong_dong()
    {
        OutpatientPrintRules.HtmlToText("<p>Tư vấn ăn uống.</p><p>Dòng 2<br>Dòng 3&nbsp;&amp; x</p>")
            .Should().Be("Tư vấn ăn uống.\nDòng 2\nDòng 3 & x");
    }

    [Fact]
    public void ToVietnamTime_cong_7_gio()
        => OutpatientPrintRules.ToVietnamTime(new DateTime(2026, 11, 20, 2, 30, 0, DateTimeKind.Utc))
            .Should().Be(new DateTime(2026, 11, 20, 9, 30, 0));

    [Fact]
    public void Format_so_va_bmi()
    {
        OutpatientPrintRules.Num(36.8m).Should().Be("36,8");
        OutpatientPrintRules.Num(62.00m).Should().Be("62");
        OutpatientPrintRules.Bmi(62m, 165m).Should().Be(22.8m);
        OutpatientPrintRules.Phone("0901234567").Should().Be("0901 234 567");
        OutpatientPrintRules.DoctorTitle(" Trần Minh Khang ").Should().Be("Trần Minh Khang");
        OutpatientPrintRules.DoctorTitle("BS. Khang").Should().Be("BS. Khang");
        OutpatientPrintRules.AgeAt(new DateOnly(1978, 9, 20), new DateOnly(2026, 11, 20)).Should().Be(48);
    }

    [Fact]
    public void DropEmptySkeleton_chi_bo_khi_toan_tieu_de()
    {
        OutpatientPrintRules.DropEmptySkeleton("Lý do khám\n\nTiền sử:\nChẩn đoán").Should().BeEmpty();
        OutpatientPrintRules.DropEmptySkeleton("Chẩn đoán\nUống thuốc đều").Should().Be("Chẩn đoán\nUống thuốc đều");
    }

    [Theory]
    [InlineData("{\"referral_group\":\"Y_TE\"}", true)]
    [InlineData("{\"referral_group\": \"TU_DEN\"}", false)]
    [InlineData("hong", false)]
    [InlineData(null, false)]
    public void IsMedicalReferral_theo_danh_muc(string? extra, bool expected)
        => OutpatientPrintRules.IsMedicalReferral(extra).Should().Be(expected);

    [Theory]
    [InlineData("{\"dieu_tri_tu_ngay\":\"2026-11-24\",\"dieu_tri_den_ngay\":\"2026-11-20\"}", false)]
    [InlineData("{\"dieu_tri_tu_ngay\":\"24/11/2026\"}", false)]
    [InlineData("{\"so_to_ct\":-1}", false)]
    [InlineData("{\"so_to_ct\":\"1.5\"}", false)]
    [InlineData("{\"so_to_ct\":0,\"dieu_tri_tu_ngay\":\"2026-11-20\",\"dieu_tri_den_ngay\":\"\"}", true)]
    public void Bv01Fields_Validate(string json, bool ok)
    {
        using var d = System.Text.Json.JsonDocument.Parse(json);
        (Bv01Fields.Validate(d.RootElement) is null).Should().Be(ok);
    }

    [Fact]
    public void AddressLine_khong_lap_don_vi_hanh_chinh()
    {
        OutpatientPrintRules.AddressLine("114 Đ 51 Phường Bình Trưng, Thành phố Hồ Chí Minh", new[] { "Thành phố Hồ Chí Minh" })
            .Should().Be("114 Đ 51 Phường Bình Trưng, Thành phố Hồ Chí Minh");
        OutpatientPrintRules.AddressLine("25 Nguyễn Huệ", new[] { "Phường Bến Nghé", "Thành phố Hồ Chí Minh" })
            .Should().Be("25 Nguyễn Huệ, Phường Bến Nghé, Thành phố Hồ Chí Minh");
        OutpatientPrintRules.AddressLine(null, Array.Empty<string>()).Should().BeNull();
    }

    [Fact]
    public void Chi_biet_nam_sinh()
    {
        ProDiabHis.Application.Patients.PatientMappingHelper.NormalizeDob(new DateOnly(1960, 7, 9), true).Should().Be(new DateOnly(1960, 1, 1));
        ProDiabHis.Application.Patients.PatientMappingHelper.FormatDob(new DateOnly(1960, 1, 1), true).Should().Be("1960");
        OutpatientPrintRules.FirstIcdInText("Tăng huyết áp (I10); Rối loạn lipid máu (E78.5)").Should().Be("I10");
    }

    [Fact]
    public async Task Render_o_moi_nam_sinh_so_to()
    {
        var pdf = await new QuestPdfOutpatientRecordExporter().ExportAsync(Sample() with
        {
            DobYearOnly = true, DateOfBirth = new DateOnly(1978, 1, 1), ReferralDiagnosis = "Nghi ĐTĐ", DischargeCondition = "Ổn định",
            SheetCounts = new[] { "7", null, "1", "2", null, "10" }, SheetOtherName = "ECG"
        });
        using var d = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var t = string.Concat(d.GetPages().SelectMany(p => p.Letters).Select(l => l.Value)).Replace(" ", "");
        t.Should().Contain("1978·48tuổi").And.NotContain("01/01/1978");
        t.Should().Contain("NghiĐTĐ").And.Contain("Ổnđịnh").And.Contain("ECG");
        var outDir = Environment.GetEnvironmentVariable("BV01_PDF_OUT");
        if (!string.IsNullOrWhiteSpace(outDir)) await File.WriteAllBytesAsync(Path.Combine(Directory.CreateDirectory(outDir).FullName, "bv01-moi.pdf"), pdf);
    }

    public static OutpatientRecordPdfContext Sample(int repeatLong = 0)
    {
        string Long(string s) => repeatLong == 0 ? s : string.Join("\n", Enumerable.Repeat(s, repeatLong));
        return new OutpatientRecordPdfContext(
            new OutpatientPrintHeader(OutpatientPrintRules.Line1, "Phòng khám nội tổng hợp thuộc chi nhánh Quận 2",
                OutpatientPrintRules.Line3, "114 Đ. 51, Phường Bình Trưng, Thành phố Hồ Chí Minh", null),
            "DIAB2611200004", "Nguyễn Thị Lan", "FEMALE", new DateOnly(1978, 9, 20), new DateOnly(2026, 11, 20),
            "Kinh", "Việt Nam", "Nhân viên văn phòng", "0901 234 567", "lan.nguyen@email.com",
            "25 Nguyễn Huệ, P. Bến Nghé, Q.1, TP.HCM", "Nguyễn Văn Nam (chồng)", "0912 345 678",
            new DateTime(2026, 11, 20, 9, 30, 0), false, null,
            "Khám định kỳ đái tháo đường; mệt mỏi, khát nước nhiều 2 tuần nay",
            Long("Đái tháo đường típ 2 phát hiện cách đây 3 năm, đang dùng metformin 850 mg × 2 lần/ngày. 2 tuần nay khát nước nhiều, tiểu nhiều, mệt mỏi."),
            "Đái tháo đường típ 2 (3 năm), tăng huyết áp; chưa ghi nhận dị ứng thuốc.", null,
            "Tỉnh, tiếp xúc tốt, da niêm mạc hồng, không phù.", null,
            "HbA1c 8,2% · Đường huyết lúc đói 9,1 mmol/L · eGFR 82 mL/ph/1,73 m²",
            "Đái tháo đường típ 2, kiểm soát đường huyết chưa đạt",
            Long("Tư vấn dinh dưỡng, vận động; tiếp tục metformin.\nHẹn tái khám sau 4 tuần."),
            new OutpatientIcdLine("Đái tháo đường típ 2 không biến chứng", "E11.9"),
            new[] { new OutpatientIcdLine("Tăng huyết áp", "I10") },
            new DateOnly(2026, 11, 20), null,
            new EmrVitalsDto(36.8m, 78, 18, 120, 80, 98, 62m, 165m, null),
            new DateTime(2026, 11, 20, 10, 0, 0), "BS. Trần Minh Khang", null, null);
    }

    private static int Pages(byte[] pdf)
    {
        using var d = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return d.NumberOfPages;
    }

    [Fact]
    public async Task Render_ban_2_trang_va_nhieu_trang()
    {
        var exporter = new QuestPdfOutpatientRecordExporter();
        var shortPdf = await exporter.ExportAsync(Sample());
        var longPdf = await exporter.ExportAsync(Sample(repeatLong: 12));

        Pages(shortPdf).Should().Be(2);
        Pages(longPdf).Should().BeGreaterThan(2);

        // Hon 3 trang -> tu them trang 4, 5...; Tong ket o cuoi; chan trang dung x/y; khong mat dong nao
        var veryLong = await exporter.ExportAsync(Sample(repeatLong: 45));
        using (var d = UglyToad.PdfPig.PdfDocument.Open(veryLong))
        {
            var pages = d.GetPages().Select(p => string.Concat(p.Letters.Select(l => l.Value)).Replace(" ", "")).ToList();
            pages.Count.Should().BeGreaterThanOrEqualTo(5);
            for (var i = 0; i < pages.Count; i++)
                pages[i].Should().Contain($"Trang{i + 1}/{pages.Count}");
            var first = pages.FindIndex(p => p.Contains("TỔNGKẾTBỆNHÁN"));
            first.Should().BeGreaterThanOrEqualTo(3);
            pages.Skip(first).Should().OnlyContain(p => p.Contains("TỔNGKẾTBỆNHÁN"));
            pages[first - 1].Should().Contain("Bácsĩkhámbệnh").And.NotContain("Xemtiếp");
            pages.Take(first - 1).Should().OnlyContain(p => p.Contains("Xemtiếptrangsau"));
            var body = string.Concat(pages.Take(first));
            System.Text.RegularExpressions.Regex.Matches(body, "Hẹntáikhámsau4tuần").Count.Should().Be(45);
            System.Text.RegularExpressions.Regex.Matches(body, "pháthiệncáchđây").Count.Should().Be(45);
        }

        var outDir = Environment.GetEnvironmentVariable("BV01_PDF_OUT");
        if (!string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            await File.WriteAllBytesAsync(Path.Combine(outDir, "bv01-2-trang.pdf"), shortPdf);
            await File.WriteAllBytesAsync(Path.Combine(outDir, "bv01-nhieu-trang.pdf"), longPdf);
            await File.WriteAllBytesAsync(Path.Combine(outDir, "bv01-rat-dai.pdf"), veryLong);
        }
    }

    [Fact]
    public void PrescribedTreatment_MoiThuocMotDong_KhongLapHamLuong()
    {
        var text = OutpatientPrintRules.PrescribedTreatment(new[]
        {
            new PrescribedDrugLine { DrugName = "Metformin 500mg", Strength = "500mg", Unit = "Viên", Quantity = 60m,
                Dosage = "1-0-0-1", Frequency = "Sau ăn", MorningDose = 1, NoonDose = 0, AfternoonDose = 0, EveningDose = 1, CachDung = "Sau ăn" },
            new PrescribedDrugLine { DrugName = "Amlodipine", Strength = "5mg", Unit = "Viên", Quantity = 30m,
                Dosage = "5mg", Frequency = "2 lần/ngày", Note = "Uống sau ăn" },
            new PrescribedDrugLine { DrugName = "Janumet 50mg/500mg", Strength = "50 mg + 500 mg", Unit = "Viên", Quantity = 15m, MorningDose = 0.5m },
        });
        Assert.Equal(
            "1. Metformin 500mg, 60 Viên, sáng 1 - tối 1, Sau ăn\n"
            + "2. Amlodipine 5mg, 30 Viên, 5mg, 2 lần/ngày, Uống sau ăn\n"
            + "3. Janumet 50mg/500mg, 15 Viên, sáng 0,5", text);
    }

    [Fact]
    public void PrescribedTreatment_KhongCoThuoc_TraNull() =>
        Assert.Null(OutpatientPrintRules.PrescribedTreatment(Array.Empty<PrescribedDrugLine>()));

    [Fact]
    public void PrescriptionSnapshot_PhanBietChuaChotVaChotRong()
    {
        Assert.Null(Bv01Fields.PrescriptionSnapshot(null));
        Assert.Null(Bv01Fields.PrescriptionSnapshot("{\"a\":\"b\"}"));
        var empty = Bv01Fields.WithPrescriptionSnapshot("{\"a\":\"b\"}", null);
        Assert.Equal("", Bv01Fields.PrescriptionSnapshot(empty));
        Assert.Contains("\"a\":\"b\"", empty);
        Assert.Equal("1. Thuốc", Bv01Fields.PrescriptionSnapshot(Bv01Fields.WithPrescriptionSnapshot(null, "1. Thuốc")));
    }

    [Fact]
    public void DiagnosisLines_TachDongIcd_GiuChuGoTayCu()
    {
        Assert.Equal(new[] { "Tăng huyết áp (I10)", "Đái tháo đường type 2 (E11.9)" },
            OutpatientPrintRules.DiagnosisLines("Tăng huyết áp (I10)\nĐái tháo đường type 2 (E11.9)"));
        Assert.Equal(new[] { "THA (I10)\nđang theo dõi" }, OutpatientPrintRules.DiagnosisLines("THA (I10)\nđang theo dõi"));
    }

    [Fact]
    public void KeepTreatmentDates_GiuGiaTriDaLuu()
    {
        var kept = Bv01Fields.KeepTreatmentDates("{\"dieu_tri_tu_ngay\":\"2026-01-01\",\"dieu_tri_den_ngay\":\"2026-01-02\",\"a\":\"b\"}",
            "{\"dieu_tri_tu_ngay\":\"2026-11-25\"}");
        using var doc = System.Text.Json.JsonDocument.Parse(kept);
        Bv01Fields.Text(doc.RootElement, Bv01Fields.TreatmentFrom).Should().Be("2026-11-25");
        Bv01Fields.Text(doc.RootElement, Bv01Fields.TreatmentTo).Should().BeNull();
        Bv01Fields.Text(doc.RootElement, "a").Should().Be("b");
    }

    [Fact]
    public void DischargeMain_VaSheetKey()
    {
        Assert.Null(Bv01Fields.DischargeMain(null));
        Assert.Null(Bv01Fields.DischargeMain("{\"chan_doan_ra_vien_icd\":\"\"}"));
        Assert.Equal(("E11.9", "ĐTĐ"), Bv01Fields.DischargeMain("{\"chan_doan_ra_vien_icd\":\"E11.9\",\"chan_doan_ra_vien_ten\":\"ĐTĐ\"}"));
        Assert.Equal("so_to_xquang", OutpatientPrintRules.SheetKey("xray"));
        Assert.Equal("so_to_khac", OutpatientPrintRules.SheetKey("ECG"));
    }

    [Fact]
    public async Task Render_ban_xem_truoc_co_dau_chim()
    {
        var exporter = new QuestPdfOutpatientRecordExporter();
        static string TextOf(byte[] pdf)
        {
            using var d = UglyToad.PdfPig.PdfDocument.Open(pdf);
            return string.Concat(d.GetPages().SelectMany(p => p.Letters).Select(l => l.Value)).Replace(" ", "");
        }
        var pdf = await exporter.ExportAsync(Sample() with { Preview = true });
        Pages(pdf).Should().Be(2);
        TextOf(pdf).Should().Contain("CHƯAKÝSỐ");
        TextOf(await exporter.ExportAsync(Sample())).Should().NotContain("CHƯAKÝSỐ");
    }
}
