# ViSend Desktop v1.2.4

## Dịch đè trong Telegram Desktop
- **Đánh số Set-of-Mark (`0..N-1`) chính xác 100% bong bóng chat**: ViSend khoanh khung & đánh số trực tiếp trên bản sao ảnh chụp vùng chat trước khi gửi Vision AI để **không bỏ sót bong bóng xanh gửi đi của chính bạn**, khớp tọa độ pixel 1:1 theo `BandIndex` và tự ưu tiên hiển thị đúng câu tiếng Việt gốc từ lịch sử gửi gần đây (`RecentHistory`).
- **Bảo vệ `⚡ Việt→Gửi` Auto-Enter**: Bỏ qua clipboard tiếng Việt khi đồng bộ ngôn ngữ thụ động để không ghi đè sai ngữ cảnh chat ngoại ngữ, tự thử lại `Ctrl+A` / `Ctrl+C` một lần khi bị trễ bộ gõ (UniKey/EVKey) và chỉ coi là chat tiếng Việt khi tin nhắn đối phương thực sự viết chủ yếu bằng tiếng Việt.
- Lớp phủ **`👁 Dịch đè`** dùng cửa sổ **WinForms double-buffered + vùng cắt `SetWindowRgn` + `WDA_EXCLUDEFROMCAPTURE`**, loại bỏ hoàn toàn hiện tượng nhấp nháy giữa tin gốc và tin dịch trên Windows (hỗ trợ cả click xuyên chuột 100%).
- Mở cuộc trò chuyện cần dịch và để cửa sổ ở phía trước. Kiểm tra nút **Dịch đè: ON**. Nếu đang tắt, bấm **Ctrl + Alt + T** một lần.
- Nếu tin nhắn vừa sửa vẫn còn hiện bản dịch cũ, chọn **⋯ → Dịch lại màn hình chat ngay**. Lệnh này xóa bản dịch tạm trong bộ nhớ và chụp lại vùng chat.
- ViSend tìm đường phân cách hai bên vùng chat. Nếu không nhận ra đường phân cách, ứng dụng dùng vùng giữa cửa sổ. Để chữ dễ đọc, tránh để cửa sổ khác che đoạn chat.
- Khi bật dịch đè, ViSend chuyển ảnh vùng chat tới Gemini hoặc Groq. Ảnh có thể chứa các nội dung khác trong vùng đó. Khi máy không hỗ trợ ẩn lớp dịch khỏi ảnh chụp, ViSend theo dõi thay đổi trên màn hình rồi ẩn bản dịch trước khi quét lại.

Ứng dụng Windows chạy ngầm siêu nhẹ ở khay hệ thống (System Tray), mang tính năng **`👁 Dịch đè trực tiếp`**, **`⚡ Việt→Gửi`**, **tự động nhận diện ngôn ngữ theo từng đoạn chat**, và **`✍️ Soạn & Dịch`** lên **mọi phần mềm Desktop trên Windows** (Telegram Desktop, Discord, WhatsApp, Slack, Zalo, WeChat, Gmail, game PC...).

## Tính năng chính
- **`👁 Dịch đè trực tiếp lên tin nhắn (`Ctrl + Alt + T`)`**:
  - Vẽ bản dịch tiếng Việt **trực tiếp đè lên từng bong bóng tin nhắn & nút bấm Bot ngoại ngữ** trên **Telegram Desktop (Qt6), Discord, WhatsApp, Slack, WeChat...** — **click xuyên qua 100% (`WS_EX_TRANSPARENT`)**, tự khớp màu nền tối/sáng, **không tự chụp lại chính mình (`WDA_EXCLUDEFROMCAPTURE`)**, tự ẩn tức thì khi cuộn/đổi app và khôi phục trong **1ms (0 lượt API)** nhờ cache hash!
  - Thuật toán **Pixel-Exact Bubble Snapping** (`BubbleSnapper`) tự đo viền thực tế của từng khung tin nhắn để căn chữ tiếng Việt vừa khít, không bị lệch hay tràn dòng.
- **Tự động nhận diện ngôn ngữ theo đoạn chat (`AUTO · ZH / EN / JA / ...`)**:
  - Hỗ trợ cả **Telegram Desktop (Qt6)** (nơi UI Automation không đọc được chữ) bằng **Vision AI (`Gemini Flash Lite` / `Groq qwen/qwen3.8-27b`)** trên vùng tin nhắn trung tâm kết hợp **cache theo hash tiêu đề chat** (lần sau chuyển lại chat cũ tốn **0 lượt API**).
  - Hỗ trợ đọc **UI Automation** (0 lượt API) cho các app Electron/WinUI (Discord, Slack...).
  - **Đồng bộ thụ động qua Clipboard**: Copy bất kỳ tin nhắn ngoại ngữ nào (`Ctrl+C`) hoặc dùng `Ctrl+Shift+Q` là thanh công cụ tự nhảy sang ngôn ngữ đó ngay lập tức (**0 lượt API**).
  - Nếu đang ở đoạn chat **tiếng Việt** trong chế độ Auto-Enter, AI tự nhận diện và giữ nguyên tiếng Việt không dịch nhầm.
- **Biểu tượng riêng & Shortcut ngoài Desktop**: Icon `ViSend` đa độ phân giải (`16–256px`) nhúng sẵn vào `ViSendDesktop.exe`, có nút **`🖥️ Tạo biểu tượng ngoài Desktop`** trong Cài đặt & menu khay hệ thống.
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
| `Ctrl + Alt + T` | Bật / Tắt **`👁 Dịch đè`** trực tiếp lên tin nhắn ngoại ngữ trên app chat |
| `Ctrl + Alt + V` | Bật / Tắt nhanh chế độ **Auto-Enter** trên app chat |

## Build & Chạy từ mã nguồn (.NET 8 Windows)
```powershell
.\build.ps1 -CreateShortcut
# Hoặc đóng gói thành 1 file ViSendDesktop.exe portable + tạo icon ngoài Desktop:
.\build.ps1 -SingleFile -CreateShortcut
```
> Cấu hình và API Key được lưu cục bộ tại `%APPDATA%\ViSendDesktop\settings.json`.
