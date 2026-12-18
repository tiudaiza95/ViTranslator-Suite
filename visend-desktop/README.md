# ViSend Desktop v1.0

Ứng dụng Windows chạy ngầm siêu nhẹ ở khay hệ thống (System Tray), mang tính năng **`⚡ Việt→Gửi`** và **`✍️ Soạn & Dịch`** lên **mọi phần mềm Desktop trên Windows** (Telegram Desktop, Discord, WhatsApp, Slack, Zalo, WeChat, Gmail, game PC...).

## Tính năng chính
- **`⚡ Việt→Gửi` tại chỗ (`Alt + Enter`)**: Gõ câu tiếng Việt ngay trong ô chat bất kỳ app nào → bấm `Alt + Enter` → tự động dịch chuẩn văn phong bản xứ bằng Groq / Gemini → dán đè & nhấn Enter gửi luôn (hoặc `Ctrl + Shift + Enter` để chỉ dán mà chưa gửi).
- **Chế độ Auto-Enter (`Ctrl + Alt + V`)**: Khi bật trên thanh nổi hoặc khay hệ thống, chỉ cần nhấn phím `Enter` bình thường trong Telegram Desktop / Discord / WhatsApp / Zalo là tự nhận diện nếu bạn đang gõ tiếng Việt thì tự dịch & gửi; còn nếu bạn gõ tiếng Anh/URL/lệnh `/start` thì gửi thẳng như bình thường.
- **`✍️ Soạn & Dịch` (`Ctrl + Shift + Y`)**: Bảng soạn thảo nổi với **Bản 1 (Chuẩn)**, **Bản 2 (Ngắn)**, **`🔍 Nghĩa thật`** (dịch ngược trung thực để kiểm tra trước khi gửi), tinh chỉnh 1 chạm (`Ngắn hơn`, `Bản xứ hơn`, `Ấm áp hơn`, `Lịch sự hơn`, `Cách khác`), ghim cửa sổ và nhớ ngôn ngữ đích riêng cho từng app.
- **`💡 Giải thích & Dịch nhanh` (`Ctrl + Shift + Q`)**: Bôi đen bất kỳ tin nhắn ngoại ngữ nào → bấm `Ctrl + Shift + Q` để xem nghĩa tiếng Việt, sắc thái, giải thích slang và bấm **`↩ Trả lời bằng Soạn & Dịch`** ngay lập tức.
- **Đa tầng Groq AI + Google Gemini AI + Multi-Key Rotation**: Hỗ trợ xoay vòng nhiều key, smart RPD cooldown khi gặp 429, tự failover sang Gemini và Google Dịch miễn phí.
- **An toàn Clipboard**: Tự động sao lưu nội dung clipboard cũ của bạn trước khi thao tác và khôi phục lại ngay sau khi dán.

## Phím tắt toàn Windows
| Phím tắt | Chức năng |
| --- | --- |
| `Alt + Enter` | Lấy câu tiếng Việt trong ô đang gõ → dịch → dán & gửi ngay |
| `Ctrl + Shift + Enter` | Dịch & dán đè vào ô chat (CHƯA nhấn Enter, để kiểm tra lại) |
| `Ctrl + Shift + Y` | Bật / Tắt bảng **`✍️ Soạn & Dịch`** |
| `Ctrl + Shift + Q` | Dịch & giải thích tiếng lóng của đoạn văn bản đang bôi đen |
| `Ctrl + Alt + V` | Bật / Tắt nhanh chế độ **Auto-Enter** trên app chat |

## Build & Chạy từ mã nguồn (.NET 8 Windows)
```powershell
.\build.ps1
# Hoặc đóng gói thành 1 file ViSendDesktop.exe portable (không cần cài .NET trước):
.\build.ps1 -SingleFile
```
> Cấu hình và API Key được lưu cục bộ tại `%APPDATA%\ViSendDesktop\settings.json`.
