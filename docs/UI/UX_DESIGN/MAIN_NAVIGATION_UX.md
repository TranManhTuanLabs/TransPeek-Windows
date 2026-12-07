# Main Navigation — UX Spec (bản nháp)

> Trạng thái: **bản nháp** — ghi lại thứ tự menu tray + cấu trúc Settings đã chốt,
> chờ Manh duyệt rồi mới thành spec chốt.

## 1. Menu tray (thứ tự đã chốt)

Header (TransPeek + version + build) →
"Text Capture from Screen" →
Manual Translation (E765) →
OCR Screen Translate (E8FE) →
OCR to Clipboard (E8C8) →
OCR to Clipboard - Translated (E774) →
Translate Selection (E70F) →
Translate Clipboard (E77F) →
Screenshot Copy (E722) →
"Barcodes / QR Codes" →
Scan Barcodes/QR Codes (EC5A) →
Settings… (E713) →
Diagnose (submenu, E946) →
Restart TransPeek (E72C) →
Quit TransPeek (E711).

- Submenu Diagnose gồm 3 mục: "List windows" (E946) → "Open windows.log" (E8A5) →
  "Record diagnostics log: Off/On" (không icon, trạng thái hiện trong nhãn).
- Gợi ý phím chỉ ở 3 mục: OCR Screen Translate, OCR to Clipboard - Translated,
  Translate Clipboard.
- "Restart TransPeek": Manh nhận xét "hơi vô nghĩa" nhưng **chưa bảo bỏ** — giữ nguyên.
- Submenu Diagnose nằm TRÊN "Restart TransPeek".

### Submenu Diagnose — spec khớp mac (Manh 03/12 02:27)

- Vị trí: submenu Diagnose trong menu tray, nằm trên "Restart TransPeek".
  (Mac: submenu nằm dưới "Check for Updates..." trong menu menubar — khác
  vị trí theo nền tảng, cùng 1 spec.)
- Trong submenu chỉ có 3 dòng: "Record diagnostics log" (bật/tắt ghi log;
  mac hiện dấu ✓ khi bật, Windows hiện "On/Off" trong nhãn — khác hình
  thức, cùng ý), "Open CPU log" (mở file log CPU + bộ nhớ, vụ máy chậm),
  "Open read log" (mở file log đọc xong, vụ chúc mừng ở Full). KHÔNG có
  nút "ghi log ngay" (thừa vì bật lên là tự ghi rồi); toggle CHỈ nằm
  trong submenu, không để 2 chỗ cho đỡ dài menu.
- Ghi log tách riêng theo từng loại sự cố, mỗi loại 1 file riêng (học
  Windows: mỗi loại sự cố 1 file log + menu mở riêng, không chung 1 file).
  Bật thì ghi CPU + bộ nhớ mỗi 5 phút vào file CPU, và 1 dòng khi đọc
  xong vào file read. Mặc định TẮT, tắt thì không ghi gì.
- Trạng thái Windows hiện tại (đã kiểm tra code thật 03/12): toggle
  "Record diagnostics log: Off/On" ĐÃ CÓ từ 29/11 (submenu Diagnose,
  setting `AppSettings.DiagnosticsLoggingEnabled`, mặc định TẮT; chỉ khóa
  các dòng log nền `[Flicker]`/`[PanelSize]`/`[Chain]` trong
  `windows.log`, "List windows" và `crash.log` không bị khóa). NHƯNG
  Windows hiện chỉ có 1 file `windows.log` chung, chưa tách file CPU/read
  riêng; và hành vi "ấn toggle đổi trạng thái mà menu không ẩn ngay"
  CHƯA CÓ — menu tray là Win32 popup (H.NotifyIcon chuyển MenuFlyout
  thành popup Win32) nên bấm mục nào menu cũng đóng, trạng thái mới chỉ
  thấy khi mở lại menu. Xem TASK_QUEUE mục NỢ (làm đợt tới).
- Nguồn: nội dung chat mac chuyển sang 03/12 02:27 (spec mac ghi ở mac
  `docs/FEATURES/FAST_READ.md` §12 — bản file lấy về cùng ngày chưa có
  mục Diagnose nên ghi theo nội dung chuyển sang).

## 2. Cửa sổ Settings

- `NavigationView` (PaneDisplayMode Left, `OpenPaneLength="250"`).
- Tab: **General, Translation, Dictionary, OCR, TTS Speech, About** — **không có tab
  Appearance** (Appearance là mục trong trang General).
- Nav pane 250: Manh **chưa phán quyết** (nếu chật → bỏ `OpenPaneLength` về 320).
- Trang General, thứ tự: đầu mục **Keyboard shortcuts** → HotkeyHint → 10 ô hotkey →
  behaviour (Launch with Windows → Watch selection automatically → How long to hover →
  Trigger icon hides after) → **Appearance** → **Setting Text Size** → **Popup Panel** →
  **Source & Translation Text Size** → **App name & Slogan Font Size** → footer đường dẫn settings.
- 10 ô hotkey = tên item tray (xem `FEATURES/SETTINGS.md` khi viết xong).
- Chi tiết từng trang Settings: xem `SETTING_UX.md` — **CHƯA VIẾT**.

## Liên kết

- [Settings UX (chưa viết)](SETTING_UX.md)
- [Tính năng Settings (chưa viết)](../../FEATURES/SETTINGS.md)
- [Tổng quan UX](APP_UX_OVERVIEW.md)
