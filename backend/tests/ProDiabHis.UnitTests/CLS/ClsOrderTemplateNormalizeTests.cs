using FluentAssertions;
using ProDiabHis.Application.CLS;
using Xunit;

namespace ProDiabHis.UnitTests.CLS;

/// <summary>HIS-009/014/008: bo mau import SUNS chi co {code,type} - phai bu ten/gia/kind tu danh muc.</summary>
public class ClsOrderTemplateNormalizeTests
{
    private static readonly Dictionary<string, ClsCatalogItem> Catalog = new(StringComparer.OrdinalIgnoreCase)
    {
        ["XN062"] = new ClsCatalogItem("XN062", "HbA1c", "LAB", "Máu", null, 150000m, null),
        ["XRAY_CXR"] = new ClsCatalogItem("XRAY_CXR", "X-quang ngực thẳng", "RAD", null, "XRAY", 80000m, null),
    };

    [Fact]
    public void Normalize_ImportedCodeOnlyItems_FillsNameKindPrice()
    {
        var json = """[{"code":"XN062","type":"LAB","is_free":false},{"code":"XRAY_CXR","is_free":true}]""";
        var items = ClsOrderTemplateSql.NormalizeItems(json, Catalog);
        items.Should().HaveCount(2);
        items[0]["name"].Should().Be("HbA1c");
        items[0]["kind"].Should().Be("LAB");
        items[0]["default_price"].Should().Be(150000m);
        items[1]["kind"].Should().Be("RAD");
        items[1]["is_free"].Should().Be(true);
    }

    [Fact]
    public void Normalize_DropsUnknownAndDuplicateCodes()
    {
        var json = """[{"code":"XN062"},{"code":"xn062"},{"code":"XN999"}]""";
        ClsOrderTemplateSql.NormalizeItems(json, Catalog).Should().HaveCount(1);
    }

    [Fact]
    public void ExtractCodes_HandlesInvalidJson()
    {
        ClsOrderTemplateSql.ExtractCodes("not json").Should().BeEmpty();
        ClsOrderTemplateSql.ExtractCodes("""[{"code":"A"},{"test_code":"B"}]""").Should().Equal("A", "B");
    }
}
