# X ViTranslator v3.1.0 (Groq + Google Gemini Multi-Key + Minimalist Native UI)

Extension giúp bạn đọc và **trò chuyện hai chiều mượt mà như người bản xứ** trên **X (`x.com` / `twitter.com`)** — bao gồm **XChat mới (`x.com/i/chat/*` trong Shadow DOM)**, **DM cổ điển (`x.com/messages/*`)**, và **Tweet / Reply / Quote**.

## Tính năng nổi bật (v3.1.0)
- **Groq + Google Gemini AI + Xoay vòng nhiều API Key:**
  - Hỗ trợ song song **Groq AI** và **Google Gemini AI** (`gemini-2.5-flash`, `gemini-2.5-flash-lite`, `gemini-2.0-flash`).
  - Nhập nhiều API key (cách nhau bằng dấu phẩy `,` hoặc xuống dòng) để tự động xoay vòng khi 1 key chạm hạn mức.
  - **Smart RPD Cooldown & Failover đa tầng:** Tự đọc thời gian chờ khi gặp lỗi 429 (`try again in ...`), bỏ qua model/key đang bận để chuyển thẳng sang Gemini hoặc model còn quota trước khi dự phòng Google Dịch.
- **Giao diện Tối giản & Gọn như tính năng gốc (Native-Grade UI):**
  - Thanh công cụ nổi thu gọn chỉ ~245px (1 dòng duy nhất): `[● EN] [⚡ Việt→Gửi] [✍️ Soạn & Dịch] [⋯]` không che thanh tìm kiếm của X.
  - Nhãn `EN / Gốc / VI` mảnh, hiện nút giải thích lóng & trả lời nhanh khi rê chuột vào tin nhắn (không làm vỡ/xuống dòng khung chat).
- **Bảng "✍️ Soạn & Dịch" (trước là Studio gửi, `Ctrl + Shift + Y`):**
  - Ghi bằng tiếng Việt, dịch sang ngôn ngữ của đối phương kèm **dịch ngược trung thực (`🔍 Nghĩa thật`)** và 2 phương án (`Bản 1 (Chuẩn)` / `Bản 2 (Ngắn)`).
  - Tùy chọn nâng cao (ngôn ngữ đích, xưng hô, lịch sử, mẫu câu) được xếp gọn vào `⚙ Tùy chọn · Lịch sử · Mẫu câu ▸`.
  - Tiết kiệm quota: Mặc định gộp lô lớn hơn và chỉ dịch câu bạn đang soạn khi bấm `Dịch` (có thể bật tự dịch khi dừng gõ trong `⚙ Tùy chọn`).

## Cách cài đặt / Cập nhật trên Chrome / Edge / Cốc Cốc
1. Mở `chrome://extensions` (hoặc `edge://extensions`).
2. Bật **Developer mode (Chế độ nhà phát triển)**.
3. Bấm **Reload (↻)** trên thẻ **X ViTranslator** (hoặc **Load unpacked** thư mục `C:\Users\Admin\.gemini\antigravity\scratch\x-vi-translator`).
4. Tải lại (F5) tab `x.com` để áp dụng phiên bản 3.1.0.
5. (Khuyên dùng) Vào [Google AI Studio](https://aistudio.google.com/apikey) lấy 1 API Key Gemini miễn phí, dán vào popup extension để dự phòng vĩnh viễn khi Groq hết RPD trong ngày.
