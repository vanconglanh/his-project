using FluentAssertions;
using ProDiabHis.Application.EMR;
using Xunit;

namespace ProDiabHis.UnitTests.EMR;

/// <summary>HIS-004: chan ky so benh an khi con truong bat buoc trong.</summary>
public class EmrRequiredFieldsTests
{
    private const string Schema = """
        [{"key":"qua_trinh_benh_ly","label":"Quá trình bệnh lý","type":"textarea","required":true},
         {"key":"ghi_chu","label":"Ghi chú","type":"text"},
         {"key":"trieu_chung","label":"Triệu chứng","type":"multiselect","required":true}]
        """;

    [Fact]
    public void Missing_WhenValuesEmpty()
        => EmrRequiredFields.FindMissing(Schema, """{"qua_trinh_benh_ly":"  ","trieu_chung":[]}""")
            .Should().Equal("Quá trình bệnh lý", "Triệu chứng");

    [Fact]
    public void Missing_WhenValuesNull()
        => EmrRequiredFields.FindMissing(Schema, null).Should().HaveCount(2);

    [Fact]
    public void None_WhenFilled()
        => EmrRequiredFields.FindMissing(Schema, """{"qua_trinh_benh_ly":"Sốt 3 ngày","trieu_chung":["sot"]}""")
            .Should().BeEmpty();

    [Fact]
    public void None_WhenNoSchema()
        => EmrRequiredFields.FindMissing(null, "{}").Should().BeEmpty();
}
