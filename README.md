# Ứng Dụng Đọc File Markdown (*.md) bằng C# WPF

Ứng dụng Windows hiện đại viết bằng **C# (.NET)**, sử dụng thư viện **Markdig** và nhân trình duyệt **Microsoft Edge WebView2** để hiển thị tài liệu Markdown (`*.md`, `*.markdown`) với định dạng chuẩn GitHub (bảng biểu, Hán tự, Pinyin, emoji, blockquote, danh sách công việc, code block...).

---

## 🌟 Tính Năng Nổi Bật

1. **Hiển thị định dạng chuẩn xác 100% như GitHub:**
   - Hỗ trợ đầy đủ bảng biểu (Tables) với đường viền, màu xen kẽ zebra.
   - Hỗ trợ font chữ tiếng Việt Unicode, chữ Hán (Hán tự 汉字) và phiên âm Pinyin có thanh điệu chuẩn như tài liệu học tiếng Trung trong hình mẫu.
   - Hỗ trợ đầy đủ Emoji: 🎬, 📺, 🪽, 🎙️, 📗...
   - Trích dẫn (Blockquotes) định dạng màu xanh chuyên nghiệp.
   - Code block có font chữ monospace và định dạng nền gọn gàng.
2. **Quản lý & Duyệt thư mục cây phân cấp (Tree View như trên GitHub / Web):**
   - **Thư mục cây đệ quy:** Hiển thị toàn bộ cấu trúc thư mục cha, thư mục con và các bài học theo dạng cây phân cấp (TreeView) chuẩn như trên GitHub.
   - **Làm mới cây thư mục (Refresh):** Có sẵn nút `🔄` ngay trên đầu cây thư mục và nút `Tải lại (F5)` trên Toolbar giúp quét lại ngay lập tức mọi file/thư mục mới tạo mà vẫn **giữ nguyên các nhánh thư mục bạn đang mở rộng**.
   - **Tự động cập nhật ngầm:** Tích hợp bộ theo dõi file (`FileSystemWatcher`), khi bạn thêm, sửa, đổi tên file ngoài Explorer/VS Code, cây thư mục sẽ tự động cập nhật theo.
   - **Mở rộng / Thu gọn linh hoạt:** Bấm vào icon thư mục `📁` / `📂` để đóng mở nhánh, có sẵn nút `➕` (Mở rộng tất cả) và `➖` (Thu gọn tất cả) ở trên đầu.
   - **Tự động định vị bài học (Auto-reveal):** Khi mở bài học, cây thư mục sẽ tự động mở đúng các nhánh cha và highlight bài học đang xem.
   - **Nút "📜 Lịch sử" (History):** Đặt ngay trên thanh Toolbar. Khi bấm vào, chuyển nhanh qua lại giữa danh sách cây bài học và lịch sử các folder đã từng mở.
   - **Chuyển bài chỉ với 1 click:** Nhấp vào file `.md` bất kỳ trong cây thư mục để đọc ngay lập tức.
3. **Thao tác nhanh chóng:**
   - **Kéo & Thả (Drag & Drop):** Kéo bất kỳ file `.md` hoặc thư mục vào cửa sổ ứng dụng để mở ngay.
   - **Mở từ dòng lệnh / Open With:** Đúp chuột vào file `.md` hoặc chuột phải chọn *Open with -> MdReaderApp.exe*.
4. **Tiện ích đi kèm:**
   - **Chế độ Sáng / Tối (Light & Dark Theme):** Nút chuyển đổi nhanh theme GitHub Light / GitHub Dark.
   - **Thu phóng cỡ chữ (Zoom):** Tăng giảm kích thước chữ linh hoạt (A- / A+ / 100%).
   - **In ấn & Xuất PDF:** Phím tắt `Ctrl + P` hoặc nút In trên thanh công cụ để in tài liệu ra giấy hoặc lưu ra file PDF.
   - **Xem Raw Markdown:** Chuyển đổi giữa chế độ xem văn bản thô và văn bản kết xuất.
   - **Icon ứng dụng chuẩn HD:** File `.exe` tích hợp sẵn bộ Icon đa độ phân giải (16px đến 256px), biểu tượng Markdown hiện đại phong cách Fluent/Windows 11, hiển thị sắc nét trên Desktop và Taskbar.

---

## 🚀 Cách Chạy & Build ra file .exe

### Cách 1: Chạy thử trực tiếp trong môi trường phát triển
```powershell
dotnet run --project MdReaderApp\MdReaderApp.csproj
```

### Cách 2: Build nhanh bằng file script
Nhấp đúp chuột vào file `build.bat` ở thư mục gốc của dự án và chọn:
- **1:** Build bản nhẹ (`~1.5 MB`, yêu cầu máy có .NET Runtime) -> file `.exe` xuất ra tại `dist\MdReaderApp_Light\MdReaderApp.exe`.
- **2:** Build bản độc lập (`Self-contained`, chạy trên mọi máy Windows không cần cài .NET) -> file `.exe` xuất ra tại `dist\MdReaderApp_Standalone\MdReaderApp.exe`.

### Cách 3: Lệnh Build thủ công từ Terminal

**Build bản nhẹ:**
```powershell
dotnet publish MdReaderApp\MdReaderApp.csproj -c Release -r win-x64 --self-contained false -o dist\MdReaderApp
```

**Build bản độc lập (chạy được trên máy khác không cần cài .NET):**
```powershell
dotnet publish MdReaderApp\MdReaderApp.csproj -c Release -r win-x64 --self-contained true -o dist\MdReaderApp_Standalone
```

---

## 📌 Cách Gán "Mở Mặc Định" Cho Mọi File .md Trên Windows
1. Nhấp chuột phải vào một file `.md` bất kỳ -> Chọn **Open with** (Mở bằng) -> **Choose another app** (Chọn ứng dụng khác).
2. Cuộn xuống chọn **Choose an app on your PC** (hoặc **Browse...**).
3. Trỏ tới file `MdReaderApp.exe` đã build.
4. Đánh dấu tích vào ô **Always use this app to open .md files** (Luôn dùng ứng dụng này để mở file .md).
5. Từ giờ, mỗi khi bạn nhấp đúp vào bất kỳ file `.md` nào trên máy tính, ứng dụng sẽ tự động khởi động và hiển thị bài viết ngay lập tức!
