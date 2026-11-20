namespace ProDiabHis.Application.CLS;

/// <summary>Sinh PDF Phieu chi dinh XN / CDHA (QuestPDF), dung chung khung thuong hieu diaB.</summary>
public interface IClsOrderSlipPdfBuilder
{
    byte[] BuildLabOrderSlip(ClsOrderSlipData data);
    byte[] BuildRadOrderSlip(ClsOrderSlipData data);

    /// <summary>HIS-008#6: 1 phieu gom nhieu nhom loai chi dinh (XN, Sieu am, X-quang, Dien tim...).</summary>
    byte[] BuildCombinedOrderSlip(ClsOrderSlipData data, IReadOnlyList<ClsOrderSlipGroup> groups);
}

/// <summary>1 nhom (loai) chi dinh tren phieu in gop.</summary>
public record ClsOrderSlipGroup(string Title, IReadOnlyList<ClsOrderSlipItemDto> Items);
