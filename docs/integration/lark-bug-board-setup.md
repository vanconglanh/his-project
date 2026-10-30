# Kết nối Lark Base (bug board HIS) cho agent / AIFactory

Tài liệu setup để một thread / hệ thống khác (vd AIFactory) đọc và cập nhật ticket bug HIS trên Lark qua API. Đã kiểm chứng chạy được ngày 30/10/2026.

> KHÔNG ghi App Secret vào tài liệu, repo, chat. Lấy secret tại Lark Developer Console → app Dia-Bot → Credentials & Basic Info.

---

## 1. App Lark dùng để gọi API

| Mục | Giá trị |
|---|---|
| Tên app | **Dia-Bot** (Production app@DiaB) |
| App ID | `cli_a9f2e3d6d6b81ed2` |
| App Secret | lấy ở Developer Console (không lưu ở đây) |
| Domain | `https://open.larksuite.com` (Lark quốc tế, tenant `sgkgryovqjc.sg.larksuite.com`) |
| Token dùng | **tenant_access_token** (app tự lấy bằng App ID + Secret, không hết hạn kiểu user token) |

Scope đã bật (Permissions & Scopes), cả Tenant token và User token:
- `bitable:app` — View, comment, edit and manage Base
- `bitable:app:readonly` — View, comment, and export Base

Thay đổi scope xong phải tạo version mới + publish (Version Management & Release).

## 2. Quyền trên Base (bắt buộc, dễ sót)

Base **DiaB Tech - Task Board** bật **Advanced permissions**, nên:
1. Thêm Dia-Bot vào collaborator (Share / Add document app) là CHƯA đủ.
2. Phải gán Dia-Bot vào một **role** trong Advanced permissions có quyền với bảng `DiaB His(Web)`. Hiện Dia-Bot đã được cấp quyền **manage**.

Triệu chứng khi thiếu: API trả `{"code":1254302,"msg":"RolePermNotAllow"}`.

## 3. Định danh bảng bug

| Mục | Giá trị |
|---|---|
| Base (app_token) | `FaAhbhLrJaCsPms7XnWlL9gngeh` |
| Bảng | `DiaB His(Web)` — table_id `tblaqjTDAwrsRcOB` |
| View | `vewBHLaAGe` |
| URL | https://sgkgryovqjc.sg.larksuite.com/base/FaAhbhLrJaCsPms7XnWlL9gngeh?table=tblaqjTDAwrsRcOB&view=vewBHLaAGe |

### Các field

| Field | Kiểu | Ghi chú |
|---|---|---|
| `ID` | AutoNumber | dạng `BM-126` (primary) |
| `Issue` | Text | tiêu đề bug |
| `Priority` | SingleSelect | `High`, `Medium`, `Low` |
| `Progress` | SingleSelect | xem mục 4 |
| `Expectation` | Text | kết quả mong muốn |
| `Mô tả bổ sung` | Attachment | ảnh/file đính kèm |
| `Date Created` | CreatedTime | |
| `Người file bug` | CreatedUser | |
| `Task Owner` | User (nhiều) | |
| `Parent items` | SingleLink | link tới record cùng bảng |

## 4. Quy ước Progress (workflow dev)

Giá trị: `Not started`, `In dev`, `Return in dev`, `In test`, `To BA`, `In product`, `Closed`, `Cancelled`.

Agent dev ĐƯỢC set:
- `In dev` khi bắt đầu làm.
- `In test` khi đã fix + deploy staging + regression xanh (kèm comment 1 dòng).
- `To BA` chỉ khi thật sự cần quyết định nghiệp vụ (ưu tiên tự chọn phương án chuẩn và ghi giả định).

Agent dev KHÔNG được set: `In product`, `Closed` (tester / PO quyết). Ticket `Return in dev` = tester trả lại, cần làm tiếp.

## 5. Cấu hình MCP (Claude Code)

Server `lark` trong `~/.claude.json` → `mcpServers`:

```json
"lark": {
  "command": "npx",
  "args": [
    "-y", "@larksuiteoapi/lark-mcp", "mcp",
    "-a", "cli_a9f2e3d6d6b81ed2",
    "-s", "<APP_SECRET>",
    "-d", "https://open.larksuite.com",
    "-t", "preset.default,bitable.v1.appTableRecord.search,bitable.v1.appTableRecord.list,bitable.v1.appTableField.list,bitable.v1.appTable.list",
    "-l", "en"
  ]
}
```

Tool dùng: `mcp__lark__bitable_v1_appTableRecord_search` / `_list` / `_update` / `_create`, `mcp__lark__bitable_v1_appTableField_list`.

**Quan trọng:** gọi KHÔNG truyền `useUAT: true` (tức dùng tenant token). `useUAT` dùng user token, hay báo `Current user_access_token is invalid or expired`.

Ví dụ đọc 5 ticket mới nhất:

```json
{
  "path": { "app_token": "FaAhbhLrJaCsPms7XnWlL9gngeh", "table_id": "tblaqjTDAwrsRcOB" },
  "data": { "field_names": ["ID", "Issue", "Progress"], "sort": [{ "field_name": "ID", "desc": true }] },
  "params": { "page_size": 5 }
}
```

## 6. Gọi trực tiếp REST (không qua MCP, vd AIFactory)

1. Lấy token: `POST https://open.larksuite.com/open-apis/auth/v3/tenant_access_token/internal` body `{"app_id":"cli_a9f2e3d6d6b81ed2","app_secret":"<APP_SECRET>"}` → `tenant_access_token` (hạn ~2 giờ, cache và làm mới).
2. Tìm record: `POST /open-apis/bitable/v1/apps/FaAhbhLrJaCsPms7XnWlL9gngeh/tables/tblaqjTDAwrsRcOB/records/search` (header `Authorization: Bearer <token>`).
3. Cập nhật: `PUT /open-apis/bitable/v1/apps/{app_token}/tables/{table_id}/records/{record_id}` body `{"fields":{"Progress":"In test"}}`.
4. Comment trên record: hiện các đợt trước comment qua giao diện (Chrome). API comment của Base chưa kiểm chứng — test trước khi dựa vào.

## 7. Lỗi thường gặp

| Lỗi | Nguyên nhân | Xử lý |
|---|---|---|
| `RolePermNotAllow` (1254302) | Dia-Bot chưa có role trong Advanced permissions | Gán role có quyền bảng DiaB His(Web) |
| `user_access_token is invalid or expired` | Gọi với `useUAT: true` | Bỏ `useUAT`, dùng tenant token |
| Scope error (99991672…) | Thiếu scope hoặc chưa publish version | Bật scope + publish |
| Tạo nhầm record rỗng | Thao tác grid / gọi create sai | Xoá ngay; agent không tự tạo ticket nếu không được yêu cầu |
