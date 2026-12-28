# ViTranslator Suite

Bộ công cụ dịch & giao tiếp đa ngôn ngữ hai chiều bằng AI (**Groq AI + Google Gemini AI + Google Dịch dự phòng**) thiết kế chuyên biệt cho người Việt nhắn tin tự nhiên như người bản xứ trên cả **Windows Desktop** lẫn **Trình duyệt**.

## Thành phần trong Suite

| Dự án | Môi trường | Phiên bản | Điểm nổi bật |
| --- | --- | --- | --- |
| [`visend-desktop/`](./visend-desktop) | **Windows App** (C# WPF, .NET 8) | `v1.5.0` | **`👁 Dịch đè trực tiếp`** (`Ctrl+Alt+T`, tách bong bóng & che ảnh Telegram, cache 1.500 bong bóng khi cuộn, nút **Gốc / Dịch** từng tin, chụp bản dịch `Ctrl+Alt+S`), văn phong tự nhiên theo từng ngôn ngữ & kiểm tra bảo toàn số/giờ/mã/liên kết, tự nhận diện ngôn ngữ từng đoạn chat, **`⚡ Việt→Gửi`**, **`✍️ Soạn & Dịch`**, **`💡 Giải thích lóng`**, kèm icon riêng & shortcut Desktop. |
| [`x-vi-translator/`](./x-vi-translator) | **Chrome / Edge Extension** | `v3.1.0` | Dịch tự động DM, **XChat (Shadow DOM)**, Tweet/Reply/Quote + **`⚡ Việt→Gửi`** & **`✍️ Soạn & Dịch`** giao diện tối giản. |
| [`telegram-vi-translator/`](./telegram-vi-translator) | **Chrome / Edge Extension** | `v3.1.0` | Hỗ trợ cả Telegram Web A (`/a/`) & Web K (`/k/`), nhóm, topic, nút Bot, lệnh `/command` + **`⚡ Việt→Gửi`** & **`✍️ Soạn & Dịch`**. |

---

## Tính năng cốt lõi chung trên cả 3 công cụ
- **Đa tầng AI (Groq + Google Gemini + Multi-Key Rotation)**:
  - Hỗ trợ nhập nhiều API key (cách nhau bởi dấu phẩy `,`) để tự động xoay vòng.
  - Đọc chính xác thời gian cooldown 429 (`Smart RPD Cooldown`), tự chuyển model / provider (Groq ⇄ Gemini → Google Dịch) không gián đoạn cuộc trò chuyện.
- **Chống Vietlish & Bắt chước văn phong đối phương**: Tự sửa lỗi chính tả tiếng Việt (`"mavel"` → `"Marvel"`), dịch mượt theo 5 sắc thái (`Tự nhiên`, `Thân mật`, `Hài hước`, `Lịch sự`, `Tech / Crypto`) kèm **`🔍 Nghĩa thật`** (dịch ngược trung thực để kiểm chứng trước khi gửi).
- **Nhất quán xưng hô & Từ điển thuật ngữ riêng**: Ghi nhớ cặp xưng hô và ngôn ngữ đích riêng cho từng app hoặc từng đoạn chat.

---

## Hướng dẫn cài đặt nhanh

### 1. ViSend Desktop (Dùng cho Telegram Desktop, Discord, App PC...)
Yêu cầu `.NET 8 SDK` trên Windows (hoặc build bản `-SingleFile` để dùng portable):
```powershell
cd visend-desktop
.\build.ps1
# Chạy app:
.\src\ViSendDesktop\bin\Release\net8.0-windows\ViSendDesktop.exe
```
Chi tiết xem thêm tại [visend-desktop/README.md](./visend-desktop/README.md).

### 2. X ViTranslator & Telegram ViTranslator (Chrome / Microsoft Edge / Cốc Cốc)
1. Mở `chrome://extensions` hoặc `edge://extensions`.
2. Bật **Developer mode (Chế độ dành cho nhà phát triển)**.
3. Chọn **Load unpacked (Tải tiện ích đã giải nén)** và trỏ vào thư mục `x-vi-translator/` hoặc `telegram-vi-translator/`.

### 3. Thêm API Key AI miễn phí
- **Groq API Key**: Lấy miễn phí tại [console.groq.com/keys](https://console.groq.com/keys) (mặc định dùng `qwen/qwen3.8-27b`, dự phòng `openai/gpt-oss-120b` / `20b`).
- **Google Gemini API Key**: Lấy miễn phí tại [aistudio.google.com/apikey](https://aistudio.google.com/apikey) (`gemini-2.5-flash` / `gemini-2.5-flash-lite`).
- Bạn có thể dùng song song cả 2 hoặc chỉ Google Dịch miễn phí (không cần key).

---

## Kiểm thử (Tests)
```powershell
# Desktop App (.NET 8)
dotnet run --project visend-desktop\tests\ViSendDesktop.Tests -c Release

# Browser Extensions (Node.js)
node x-vi-translator\tests\run_tests.js
node telegram-vi-translator\tests\run_tests.js
```

## Giấy phép
Phát hành dưới giấy phép [MIT](./LICENSE).
