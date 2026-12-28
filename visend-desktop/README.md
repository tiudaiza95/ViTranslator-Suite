# ViSend Desktop v1.5.0

## Xem từng tin và chụp bản dịch

- Bấm **Gốc** cạnh một tin để hiện tin trong ứng dụng chat. Bấm **Dịch** ở cùng vị trí để xem lại ngay. Khi cuộn hoặc đổi cuộc trò chuyện, ViSend trở về chế độ dịch.
- Khi bản dịch đang hiện, chọn **Chụp** hoặc nhấn **Ctrl + Alt + S** rồi **Ctrl + V** để dán ảnh. Ảnh thay nội dung clipboard và có cả tiêu đề, ảnh đính kèm cùng các nội dung đang hiện trong vùng chat. Kiểm tra trước khi chia sẻ. ViSend ghép ảnh trên máy. Công cụ chụp của Windows có thể chỉ thấy bản gốc vì ViSend ẩn lớp dịch khi quét.
- Telegram Desktop dùng màu và hình dạng bong bóng để giữ vùng chữ, gồm chú thích riêng, và che các vùng khác trước khi gửi cho AI. Khi không tìm thấy bong bóng, ViSend báo **Chưa thấy chữ** và không gửi ảnh toàn vùng. Bộ lọc có thể nhầm với ảnh có bố cục như tin nhắn, nền tùy chỉnh hoặc tin bị cắt. Các ứng dụng khác vẫn dùng ảnh vùng chat và yêu cầu AI bỏ qua nội dung trong ảnh đính kèm.
- Nếu AI bỏ sót tin đã đánh số, ViSend tự thử lại một lần cho phần còn thiếu. Di chuột lên nút Dịch đè để xem lý do khi không có bản dịch.

## Chất lượng hội thoại

- Chọn văn phong trong **Soạn & Dịch**. Trong **Tùy chọn**, chọn cách xưng hô theo thứ tự người dùng / đối phương. Với **Em / Anh**, tin của bạn xưng em, tin của đối phương xưng anh. Chọn **Tự động** nếu chưa rõ quan hệ.
- Khi có câu gần nhất của đối phương phù hợp với ngôn ngữ đích, ViSend có thể dùng câu đó làm ngữ cảnh tối đa 5 phút, kể cả khi khóa ngôn ngữ. Văn bản sao chép thụ động chỉ dùng để gợi ý ngôn ngữ.
- Chế độ dịch đè, giải thích, soạn và chỉnh câu đều nhận chỉ dẫn về xưng hô và thuật ngữ. Chất lượng phụ thuộc vào mô hình, nội dung và ngữ cảnh có sẵn. Bản dịch ngược là gợi ý kiểm tra, không phải xác minh độc lập.
- Khi nhận diện ngôn ngữ qua ảnh thiếu chắc chắn hoặc phát hiện số, giờ, liên kết, tên người dùng hay mã trong dấu nháy ngược bị thay đổi, phím tắt tự gửi chỉ chèn bản dịch để bạn kiểm tra. Trong bảng soạn, xem cảnh báo trước khi gửi. Tùy chọn rút gọn có thể ẩn nếu thiếu chi tiết. Các kiểm tra này không phát hiện hết lỗi về nghĩa.
- Hỗ trợ chọn thêm tiếng Ukraina, Ả Rập và Bồ Đào Nha.

## Dịch đè khi cuộn

- Mở đoạn chat và kiểm tra **Dịch đè · Bật** trên thanh nổi. Bấm **Ctrl + Alt + T** để bật hoặc tắt. Nếu hiện **Cần AI**, chọn Groq hoặc Gemini và nhập khóa ở **⋯ → Cài đặt**.
- Khi cuộn, ViSend tìm lại từng bong bóng bằng dấu vân tay của vùng ảnh bên trong, phía hiển thị, ứng dụng và tiêu đề gần khớp. Bản dịch được đặt lại ở tọa độ mới. Nếu nhận ra toàn bộ các khung đã đánh số, ViSend bỏ qua cả bước tạo ảnh JPEG và gọi Vision.
- Khi có tin mới, chỉ các khung chưa biết được đánh số để yêu cầu dịch. Ảnh gửi cho dịch vụ AI **vẫn chứa vùng chat làm ngữ cảnh**, kể cả các tin cũ và phần cửa sổ khác che lên đó. Trên Windows hỗ trợ loại trừ lớp phủ khỏi ảnh chụp, các câu cũ có thể hiện trước trong lúc chờ dịch thêm.
- Bộ nhớ tạm chứa tối đa **1.500 bong bóng** trong RAM, hết hạn sau **30 phút không dùng** theo từng mục. Không ghi ảnh hay bộ nhớ dịch đè xuống đĩa. Thoát ứng dụng, lưu Cài đặt hoặc dùng **⋯ → Dịch lại màn hình chat ngay** sẽ xóa bộ nhớ dịch đè. Lịch sử soạn và gửi được lưu riêng theo cấu hình hiện có.
- Nếu bong bóng bị cắt, đổi màu, thay đổi nội dung hoặc kích thước, ViSend có thể dịch lại. Ngoài Telegram, khi không tách được bong bóng, ViSend vẫn dùng chế độ dịch theo ảnh toàn vùng. Nhận diện vị trí, tiêu đề chat và ngôn ngữ chỉ là ước lượng.
- **Soạn & Dịch** xóa kết quả cũ khi sửa tiếng Việt. Chế độ tự động có thể dùng ảnh ngữ cảnh của ứng dụng trong danh sách khi mở bảng soạn, nếu chưa có ngữ cảnh chữ. Ảnh này chỉ dùng trong một phút và được bỏ khi ẩn bảng.
- ViSend kiểm tra cửa sổ đích và tiêu đề khi đọc được trước khi dán và gửi. Ứng dụng không xác nhận việc giao tin. Với nội dung quan trọng, dùng **Ctrl + Shift + Enter** để chèn và xem lại trước khi gửi.

## Tính năng chính
- **`👁 Dịch đè trực tiếp lên tin nhắn (`Ctrl + Alt + T`)`**:
  - Vẽ bản dịch tiếng Việt lên từng bong bóng tin nhắn và nút bấm, tự khớp màu sáng hoặc tối. Chuột vẫn thao tác được với ứng dụng phía dưới.
  - ViSend dùng viền bong bóng để canh chữ và vị trí khung dịch. Có thể trỏ vào nút Dịch đè để xem số bản dịch vừa khôi phục.
- **Tự động nhận diện ngôn ngữ theo đoạn chat (`AUTO · ZH / EN / JA / ...`)**:
  - Hỗ trợ cả **Telegram Desktop (Qt6)** (nơi UI Automation không đọc được chữ) bằng **Vision AI (`Gemini Flash Lite` / `Groq qwen/qwen3.8-27b`)** trên vùng tin nhắn trung tâm kết hợp **cache theo hash tiêu đề chat**.
  - Hỗ trợ đọc **UI Automation** (0 lượt API) cho các app Electron/WinUI (Discord, Slack...).
  - **Đồng bộ thụ động qua Clipboard**: Copy bất kỳ tin nhắn ngoại ngữ nào (`Ctrl+C`) hoặc dùng `Ctrl+Shift+Q` là thanh công cụ tự nhảy sang ngôn ngữ đó ngay lập tức (**0 lượt API**).
  - Nếu đang ở đoạn chat **tiếng Việt** trong chế độ Auto-Enter, AI tự nhận diện và giữ nguyên tiếng Việt không dịch nhầm.
- **Biểu tượng riêng & Shortcut ngoài Desktop**: Icon `ViSend` đa độ phân giải (`16–256px`) nhúng sẵn vào `ViSendDesktop.exe`, có nút **`🖥️ Tạo biểu tượng ngoài Desktop`** trong Cài đặt & menu khay hệ thống.
- **`⚡ Việt→Gửi` tại chỗ (`Alt + Enter`)**: Gõ câu tiếng Việt ngay trong ô chat bất kỳ app nào → bấm `Alt + Enter` → dịch theo văn phong đã chọn bằng Groq / Gemini → dán đè & nhấn Enter gửi luôn (hoặc `Ctrl + Shift + Enter` để chỉ dán mà chưa gửi).
- **Chế độ Auto-Enter (`Ctrl + Alt + V`)**: Khi bật trên thanh nổi hoặc khay hệ thống, chỉ cần nhấn phím `Enter` bình thường trong Telegram Desktop / Discord / WhatsApp / Zalo là tự nhận diện nếu bạn đang gõ tiếng Việt thì tự dịch & gửi; còn nếu bạn gõ tiếng Anh/URL/lệnh `/start` thì gửi thẳng như bình thường.
- **`✍️ Soạn & Dịch` (`Ctrl + Shift + Y`)**: Bảng soạn thảo nổi với **Bản 1 (Chuẩn)**, **Bản 2 (Ngắn)**, **`🔍 Nghĩa thật`** (dịch ngược trung thực để kiểm tra trước khi gửi), tinh chỉnh 1 chạm (`Ngắn hơn`, `Bản xứ hơn`, `Ấm áp hơn`, `Lịch sự hơn`, `Cách khác`), ghim cửa sổ và nhớ ngôn ngữ đích riêng cho từng app.
- **`💡 Giải thích & Dịch nhanh` (`Ctrl + Shift + Q`)**: Bôi đen bất kỳ tin nhắn ngoại ngữ nào → bấm `Ctrl + Shift + Q` để xem nghĩa tiếng Việt, sắc thái, giải thích slang và bấm **`↩ Trả lời bằng Soạn & Dịch`** ngay lập tức.
- **Đa tầng Groq AI + Google Gemini AI + Multi-Key Rotation**: Hỗ trợ xoay vòng nhiều key, smart RPD cooldown khi gặp 429, tự failover sang Gemini và Google Dịch miễn phí.
- **Clipboard** lưu và khôi phục văn bản khi có thể. Ảnh, tệp và định dạng phong phú không được sao lưu.

## Phím tắt toàn Windows
| Phím tắt | Chức năng |
| --- | --- |
| `Alt + Enter` | Lấy câu tiếng Việt trong ô đang gõ → dịch → dán & gửi ngay |
| `Ctrl + Shift + Enter` | Dịch & dán đè vào ô chat (CHƯA nhấn Enter, để kiểm tra lại) |
| `Ctrl + Shift + Y` | Bật / Tắt bảng **`✍️ Soạn & Dịch`** |
| `Ctrl + Shift + Q` | Dịch & giải thích tiếng lóng của đoạn văn bản đang bôi đen |
| `Ctrl + Alt + S` | Sao chép ảnh vùng chat có bản dịch |
| `Ctrl + Alt + T` | Bật / Tắt **`👁 Dịch đè`** trực tiếp lên tin nhắn ngoại ngữ trên app chat |
| `Ctrl + Alt + V` | Bật / Tắt nhanh chế độ **Auto-Enter** trên app chat |

## Build & Chạy từ mã nguồn (.NET 8 Windows)
```powershell
.\build.ps1 -CreateShortcut
# Hoặc đóng gói thành 1 file ViSendDesktop.exe portable + tạo icon ngoài Desktop:
.\build.ps1 -SingleFile -CreateShortcut
```
> Cấu hình và API Key được lưu cục bộ tại `%APPDATA%\ViSendDesktop\settings.json`.
