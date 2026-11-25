import type { TourDefinition } from "./types";

/** Tour hướng dẫn màn hình Chi tiết lượt khám (bác sĩ). */
export const encounterDetailTour: TourDefinition = {
  id: "encounter-detail",
  name: "Hướng dẫn màn hình Khám bệnh",
  steps: [
    {
      title: "Hướng dẫn màn hình Khám bệnh",
      description:
        "Màn hình chi tiết một lượt khám: bắt đầu khám, ghi bệnh án điện tử (EMR), chỉ định CLS, kê đơn, ký số và kết thúc khám. Đi qua vài bước để nắm quy trình chuẩn.",
    },
    {
      selector: '[data-tour="enc-start"]',
      title: "Bắt đầu khám",
      description:
        "Bấm \"Bắt đầu khám\" khi mời bệnh nhân vào phòng — trạng thái lượt khám chuyển sang Đang khám và tính thời gian mở bệnh án.",
      side: "bottom",
      align: "end",
    },
    {
      selector: '[data-tour="enc-emr-template"]',
      title: "Chọn mẫu bệnh án",
      description:
        "Chọn mẫu bệnh án hệ thống hoặc mẫu tuỳ chỉnh phù hợp chuyên khoa trước khi ghi nội dung khám — mẫu quyết định các trường biểu mẫu có cấu trúc hiển thị bên dưới.",
      side: "bottom",
      align: "start",
    },
    {
      selector: '[data-tour="enc-vital"]',
      title: "Ghi sinh hiệu",
      description:
        "Nhập thẳng vào ô, rời ô là lưu. Bấm Chỉ số khác để nhập SpO2, đường huyết, đau; nhập từ máy InBody ở liên kết bên cạnh. Chỉ số bất thường hiện màu đỏ.",
      side: "left",
      align: "start",
    },
    {
      selector: '[data-tour="enc-tabs"]',
      title: "Các tab nghiệp vụ trong ca khám",
      description:
        "Chuyển qua các tab: Bệnh án, Chỉ định, Xử trí thuốc, Kết quả CLS, Tái khám, Tập tin, Chẩn đoán, Tiền sử. Số ở cuối tab là số mục hoặc kết quả mới.",
      side: "bottom",
      align: "start",
    },
    {
      selector: '[data-tour="enc-finish"]',
      title: "Kết thúc khám",
      description:
        "Bấm \"Kết thúc khám\" để kiểm tra mục còn thiếu, ký số bệnh án và đóng lượt khám trong một bước.",
      side: "bottom",
      align: "end",
    },
  ],
};
