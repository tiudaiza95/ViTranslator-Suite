# Telegram ViTranslator v3.1.0 (Groq + Google Gemini Multi-Key + Minimalist Native UI)

Extension giúp bạn xem và **trò chuyện hai chiều mượt mà như người bản xứ** trên **Telegram Web (`web.telegram.org`, cả Web A `/a/` và Web K `/k/`)**, hỗ trợ nhóm, topic, chat riêng, tin nhắn Bot, nút bấm Bot và lệnh `/command`.

## Tính năng nổi bật (v3.1.0)
- **Groq + Google Gemini AI + Xoay vòng nhiều API Key:**
  - Hỗ trợ song song **Groq AI** và **Google Gemini AI** (`gemini-2.5-flash`, `gemini-2.5-flash-lite`, `gemini-2.0-flash`).
  - Nhập nhiều API key (cách nhau bằng dấu phẩy `,` hoặc xuống dòng) để tự động xoay vòng khi 1 key chạm hạn mức.
  - **Smart RPD Cooldown & Failover đa tầng:** Tự đọc thời gian chờ khi gặp lỗi 429, bỏ qua slot đang bận và tự động chuyển sang Gemini hoặc model còn quota trước khi dùng Google Dịch.
- **Giao diện Tối giản & Gọn như tính năng gốc (Native-Grade UI):**
  - Thanh công cụ nổi thu gọn chỉ ~245px (1 dòng duy nhất): `[● AUTO] [⚡ Việt→Gửi] [✍️ Soạn & Dịch] [⋯]`.
  - Nhãn `EN / Gốc / VI` mảnh, hiện nút giải thích lóng & trả lời nhanh khi rê chuột vào tin nhắn.
- **Bảng "✍️ Soạn & Dịch" (trước là Studio gửi, `Ctrl + Shift + Y`):**
  - Gõ tiếng Việt, dịch sang ngôn ngữ của đối phương kèm **dịch ngược trung thực (`🔍 Nghĩa thật`)** và 2 phương án (`Bản 1 (Chuẩn)` / `Bản 2 (Ngắn)`).
  - Tùy chọn nâng cao (ngôn ngữ đích, xưng hô, lịch sử, mẫu câu) được xếp gọn vào `⚙ Tùy chọn · Lịch sử · Mẫu câu ▸`.
  - Tiết kiệm quota tối đa nhờ gộp lô lớn hơn và tắt dịch tự động liên tục khi đang gõ nháp.

## Cách cài đặt / Cập nhật trên Chrome / Microsoft Edge / Cốc Cốc
1. Mở `edge://extensions` hoặc `chrome://extensions`.
2. Bật **Developer mode (Chế độ dành cho nhà phát triển)**.
3. Bấm **Reload (↻)** trên thẻ **Telegram ViTranslator** (hoặc **Load unpacked** thư mục `C:\Users\Admin\.gemini\antigravity\scratch\telegram-vi-translator`).
4. Tải lại (F5) tab `https://web.telegram.org/` để sử dụng phiên bản 3.1.0.
5. (Khuyên dùng) Vào [Google AI Studio](https://aistudio.google.com/apikey) lấy 1 API Key Gemini miễn phí, dán vào popup extension để dự phòng vĩnh viễn khi Groq hết RPD trong ngày.
