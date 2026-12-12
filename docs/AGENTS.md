# AGENTS.md — TransPeek-Windows

> Quy tắc làm việc cho AI (Muse) trong repo này. Đọc trước khi làm việc.
> Bối cảnh tổng: `AI_CONTEXT.md`. Trạng thái hiện tại: `PROJECT_STATE.md`.
> Bản đồ docs: `STRUCTURE_MAP.md`.

## 1. Commit và đẩy code

- **Đẩy các file liên quan GỘP 1 COMMIT**, không đẩy từng file qua web editor
  (mỗi lần sửa web là 1 commit, repo đi qua trạng thái dở dang, CI đỏ giữa chừng).
- **Tách bước rủi ro vs gộp sửa độc lập (Manh 2026-11-29):** sửa nhỏ ĐỘC LẬP
  thì gộp 1 commit + 1 run CI + 1 lượt test (đỡ tốn CI); việc RỦI RO, bước sau
  dựa bước trước thì TÁCH từng bước nhỏ, mỗi bước 1 commit riêng — CI đỏ thì
  biết đúng bước nào hỏng, revert được đúng bước đó mà giữ phần ngon. Ví dụ:
  WordPlayer tách 4-5 bước (interface+player → nối timer → nối loa → resume
  đúng từ → dọn code trùng); TokenIndexMap (code mới, không đổi hành vi) thì
  1 commit là đủ.
- **KHÔNG đẩy commit mới khi run trước còn đang chạy**
  (2 run chồng nhau làm bước Create/Delete pre-release đua nhau xoá bản mới hơn).
- **Commit chỉ sửa docs (`docs/**`, `*.md`) KHÔNG trigger CI** (do `paths-ignore`).
  Muốn chạy lại build phải có thay đổi ở file code.
- **Local phải đồng bộ mới nhất theo main trước khi đẩy** — tránh dùng code cũ.
- **Trước khi gộp PR: sync main vào nhánh (Manh 2026-12-02, học theo mac):**
  merge main → nhánh ở local rồi đẩy, giải quyết xung đột trên nhánh, CI
  xanh trên nhánh rồi mới PR. Bài học PR #7: nút "Update branch" trên
  GitHub bấm không được vì xung đột ở `ReadSelectionMonitor.cs` — nhánh
  không sync được bằng nút bấm, 2 xung đột (TASK_QUEUE.md +
  ReadSelectionMonitor.cs) phải gỡ lúc gộp mà cách gỡ chưa từng chạy CI
  trên nhánh; Esc cũng phải copy tay 5 file sang nhánh chỉ vì nhánh kém
  main. (Nút "Always suggest updating pull request branches" trên repo
  vẫn OFF — sync bằng merge local, không qua nút GitHub.)
- **Bản làm việc local có thể thiếu file sau merge qua trình duyệt** (bài học
  2026-11-21: bản main thiếu đúng 4 file của PR #3, bản nhánh này thiếu 2
  file + 6 file stale — merge qua trình duyệt không qua snapshot push nên
  local không có): trước khi làm việc, đối chiếu cây file local với nhánh
  qua API (`git trees ... recursive=1`), khôi phục file thiếu/stale từ raw
  ghim commit rồi mới sửa; kiểm tra hash file sẽ sửa so với nhánh để khỏi
  đẩy code cũ đè code mới.
  2026-11-21: bản main thiếu đúng 4 file của PR #3 — merge qua trình duyệt
  không qua snapshot push nên local không có): trước khi làm việc, đối chiếu
  cây file local với main qua API (`git trees ... recursive=1`), khôi phục
  file thiếu từ raw ghim commit rồi mới sửa; kiểm tra hash file sẽ sửa so
  với main để khỏi đẩy code cũ đè code mới.
- Sau mỗi lần đẩy, **tự theo dõi run CI mới nhất tới khi kết luận**, rồi báo kết quả.

## 2. Theo dõi CI

- Xem trạng thái xanh/đỏ qua **API GitHub** (poll thưa 5–10 phút/lần, chỉ lúc run đang
  chạy, xong là dừng). **Đọc log CI qua API bị chặn (403) — dùng thẳng trình duyệt.**
- Khi CI bị huỷ do push mới đè lên (concurrency cancel) thì **không cần báo**;
  chỉ báo CI xanh (kèm link tải) hoặc CI đỏ thật.
- **Báo nhanh khi run kết luận**, đừng để Manh phải hỏi "sao build lâu thế".

## 3. Sửa UI — khung trước, sửa sau

- **Trước khi sửa UI: lên khung layout trước, Manh duyệt khung, rồi mới sửa dần theo khung.**
  Không đẩy bản mò từng lỗi vặt bắt Manh test từng bản.
- **Bài học chuỗi #150→#159 (bug che loa):** nâng min output card 150→160→170→180→
  210→218 mà không tìm nguyên nhân gốc — không lần nào hết. Đừng lặp lại:
  **điều tra nguyên nhân trước (cần bằng chứng: ảnh/video đo được), rồi mới sửa.**
- **Chuỗi #149→#164 — kết thúc (23/11):** fix #161 (rút hint) dựa trên kết luận SAI —
  hint đổi chiều cao theo chiều rộng là thật nhưng không phải nguyên nhân che loa:
  #161 vẫn che, #163 (+20 cardMin) vẫn che, fix #164 vẫn che. **Nguyên nhân thật:
  khung cửa sổ thừa 16x16** — `SetBorderAndTitleBar(false, false)` để sót `WS_DLGFRAME`
  (+ `WS_THICKFRAME` vì panel resizable); chỉ icon được strip frame, panel thì không.
  Mọi chiều cao (công thức min + phép đo baseline) đều tính cho vùng hiển thị nhưng đặt
  theo kích thước ngoài → vùng hiển thị thực thiếu 16px → ô output nhận 210 thay vì tối
  thiểu 218 → loa/copy ở đáy ô bị che ~8px. **Bằng chứng quyết định là log số thật:**
  bản chẩn đoán 22/11 ghi `[PanelSize]` (outer 420x554, client 404x538, frame=16x16)
  trên máy Manh 23/11 — khớp đúng repro (mở lần đầu đã che; 1 chữ bị che, 3 dòng không
  bị: chỉ khi card ở mức tối thiểu mới bị kẹp). **Fix: gỡ khung panel** (`WindowHelpers.
  StripWindowFrame`, tách từ `TransparentWindow.RemoveWindowFrame`, chỉ gỡ khung —
  panel vẫn là card mờ đục), nhánh `fix/panel-strip-frame`. **Kết quả test #241 (23/11):
  gỡ khung chỉ gỡ được 2px (frame 16x16 → 14x14), loa vẫn che — giả thuyết gỡ khung
  triệt để BỊ BÁC.** Tăng min card 218 → 232 (Manh chỉ) cũng không hết: test #248
  (23/11) frame vẫn 14x14, card thấy được chỉ 218 thay vì 232 — **gốc là CÔNG THỨC:
  minH tính bằng số đo trong (client) nhưng đặt làm chiều cao ngoài, thiếu đúng khung.**
  **Fix đúng (hướng 2, Manh chốt 23/11 — TRẢ KHUNG + SỬA CÔNG THỨC):** gỡ bỏ
  `StripWindowFrame` ở panel (trả bo tròn + bóng đổ), card về lại
  218, cộng khung đo live vào `ComputeMinPanelHeight` (outer = nhu cầu client + frame).
  **XÁC MINH bằng số thật (Manh test #250, 24/11):** frame 16x16, minH=570
  (304+218+8+24+16), card thấy được đúng 218 — **loa HẾT CHE**, bo tròn về lại, kéo thu
  nhỏ dừng đúng điểm. **Pin VẪN MỜ — giả thuyết "gỡ khung làm mờ pin" BỊ BÁC** (khung đã
  trả lại mà pin vẫn mờ); pin là việc riêng, điều tra sau, không chặn gộp PR #6.
  Log `[PanelSize]` giữ lại để xác nhận số mới trên bản test.
  Bài học: (1) có bằng chứng rồi vẫn phải hỏi **sửa đúng tầng chưa**; (2) quan sát của
  user (mở lần đầu đã che, kéo nhỏ dừng đúng điểm che) loại được cả loạt giả thuyết —
  **hỏi user "nó thay đổi theo cái gì" trước khi đoán**; (3) comment trong code cũng có
  thể sai — tin bằng chứng, không tin comment; (4) **đo bằng log số thật rồi mới sửa**
  (rule §9) — mò số 150→218 sáu vòng không lần nào hết.
  Chi tiết kỹ thuật đầy đủ ở `UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md` §6.
- Số đã chốt trong `UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md` là spec — đổi số cần Manh duyệt,
  và cập nhật doc trong cùng đợt.
- **Native trước, tự chế sau (Manh 2026-11-19):** khi cần 1 tính năng/control,
  CHECK NATIVE TRƯỚC — native có sẵn và hỗ trợ ngon (đủ dùng, đúng chuẩn hệ
  thống) thì dùng native; chỉ tự chế khi native KHÔNG có hoặc KHÔNG hỗ trợ đủ
  tốt. Tự chế thì **báo Manh 1 câu trước** rồi mới làm (native không có tính
  năng đó, muốn làm phải tự chế, anh có đồng ý không). Ví dụ: dropdown tìm
  kiếm 249 ngôn ngữ — AutoSuggestBox là control native sinh ra để gõ-tìm,
  dùng luôn, không moi TextBox trong template ComboBox ra tự chế.

## 4. Tra tên API / enum / glyph

- **Mở thẳng tài liệu chính chủ Microsoft Learn TRƯỚC khi viết code.**
  Không dùng tên nhớ từ WPF/UWP, không tin trang thứ ba.
- Bài học: con trỏ resize ngang sai 3 lần (`SizeWe` → `SizeEastWest` → đúng
  `SizeWestEast`), CI đỏ #82–#84. Cùng lỗi lặp lại 18/11: `BaselineAlignment`
  trên `Run` là thuộc tính chỉ có ở WPF, WinUI không có — dùng là vỡ build
  #178 (WMC0011); A+ vẽ bằng Grid chứa 2 TextBlock riêng thay vì 2 Run.
- **Glyph mới đã kiểm chứng trên Microsoft Learn 2026-11-20
  (feature/focus-timer-decor):** Clock **E917** (header thẻ Focus & Rest —
  mac dùng "timer", WinUI không có glyph "Timer"), Heart **EB51** (mục
  Focus — mac "heart"), Walk **E805** (mục Rest eyes — mac "figure.walk"),
  Cafe **EC32** (màn countdown Rest window — mac "cup.and.saucer.fill"),
  Ringer **EA8F** (chuông banner — mac "bell.fill").
- **Glyph mới đã kiểm chứng trên Microsoft Learn 2026-11-21
  (feature/fastread-speaker-style2):** Volume **E767** (loa bật tiếng —
  mac "speaker.wave.2.fill"), Mute **E74F** (loa tắt tiếng — mac
  "speaker.slash.fill").
- **Bài học CI #193–#196 (2026-11-19):** `Window` trong WinUI 3 KHÔNG có
  `IsLoaded` — chỉ `FrameworkElement` mới có. **Bài học CI #198:** biến
  vòng lặp không được trùng tên với biến đang sống ở scope ngoài (CS0136).
- **Bài học CI #202 (2026-11-20):** `DispatcherTimer` thuộc namespace
  `Microsoft.UI.Xaml`, KHÔNG phải `Microsoft.UI.Dispatching` (đã xác
  minh trên Microsoft Learn). File nào dùng DispatcherTimer mà chỉ có
  `using Microsoft.UI.Dispatching;` thì build lỗi CS0246.
- **Bài học Space (2026-11-21):** `KeyDown` (bubble) tới parent CHỈ SAU
  KHI nút đang focus đã xử lý Space — muốn chặn Space trước nút thì
  dùng `PreviewKeyDown` (tunnel, đã xác minh trên Microsoft Learn:
  `UIElement` có `PreviewKeyDownEvent`). Dùng cho phím Play/Pause khi
  đang đọc (panel / Rest window / Full window đều đổi sang Preview).
- **Bài học CI #215 (2026-11-21):** `TextBlock` trong WinUI KHÔNG có
  `Background` (chỉ WPF mới có — bẫy WPF→WinUI như `BaselineAlignment`
  ở CI #178); muốn tô nền dòng chữ thì bọc TextBlock trong `Border` và
  tô `Border.Background`. **`DispatcherTimer` KHÔNG có thuộc tính
  `DispatcherQueue`** — muốn marshal event về UI thread thì capture
  `DispatcherQueue.GetForCurrentThread()` ở constructor (view model
  luôn được tạo trên UI thread). 2 lỗi này làm kiểu
  `Style2ReadingView` không biên dịch được nên XAML gọi nó cũng lỗi
  theo (WMC0001 + WMC9999 chỉ là hệ quả).
- **Bài học CI #224 (2026-11-21):** record/model dùng chung giữa Core
  và app PHẢI khai ở top-level namespace, không lồng trong `static
  class` — lồng trong class thì file khác không dùng được tên trần
  (CS0246: `RsvpPhrase` lồng trong `RsvpEngine`, view model không thấy);
  WMC0001 + WMC9999 lại chỉ là hệ quả (mẫu CI #215).
- **Glyph đã kiểm chứng trên Microsoft Learn 2026-11-21
  (feature/fastread-speaker-style2):** ArrowExpand **E9E3** (gạch
  chéo 2 đầu mũi tên — nút Maximize, thay ô vuông E922 trông như
  stop; đã xem ảnh glyph thật trên trang Segoe Fluent Icons).
- **Glyph Play E768 ĐÃ BỎ (2026-12-11, feature/celebration-confetti):**
  tam giác nút play từng là hạt pháo (FontIcon E768) nhưng đã xóa hẳn —
  nghi phạm chính của crash #332 (2 lần cùng chữ ký 0xc000027b, offset
  0x3a7515); thoi vàng thay sao là đủ. Nếu sau này muốn lại tam giác
  thì làm bằng cách khác, không treo FontIcon lúc chạy.
- **Bài học drag chuột (2026-11-21):** `IsLeftButtonPressed` ĐÚNG
  cả với touch (touch chạm mặt cũng là "primary action") — muốn
  chỉ chuột thì gate bằng `PointerDeviceType.Mouse`
  (`Microsoft.UI.Input.PointerDeviceType`, đã xác minh trên
  Microsoft Learn). Kéo đổi số thì áp live với `save: false`,
  lưu 1 lần lúc thả (mẫu `SetContextSizeRatio`).
- **Bài học Space toàn cục (2026-11-21):** `GetAsyncKeyState` trả
  bit thấp (0x0001) = phím đã bấm từ lần gọi trước — bắt được cú
  bấm nhanh lọt giữa 2 lần poll; bit cao (0x8000) = phím đang giữ.
  Dùng cả 2 (cạnh xuống HOẶC bấm-nhả giữa 2 tick) thì 1 lần bấm
  chỉ kích hoạt 1 lần, giữ phím không lặp lại. Nhớ xả (flush) bit
  thấp khi bắt đầu poll, không thì phím bấm trước lúc start cũng
  kích hoạt 1 lần. `VK_SPACE` = 0x20 (Microsoft Learn, Virtual-Key
  Codes); `GetForegroundWindow()` cho biết cửa sổ nào đang focus —
  poll phải bỏ qua khi chính cửa sổ mình đang focus (đường
  `PreviewKeyDown` đã xử lý Space rồi, làm nữa là bấm 1 lần mà
  toggle 2 lần).

## 5. Quy tắc chung

- **Ngắn, hiểu rõ thì làm luôn; dài, chưa rõ, việc nhiều thì hỏi lại** (Manh 18/11/2026, áp dụng mọi repo): (1) trình khung cho anh duyệt trước khi làm; (2) xong rồi thì tóm tắt những gì đã làm.
- **KHÔNG hardcode** — mọi thứ không nên fix cứng trừ khi thật sự cần; phải có tính
  mở rộng hoặc tự nhận diện.
- GitHub App/connector **không sửa được `.github/workflows/*` (403)**, không xoá được
  file, không tạo được release. Workflow sửa từ Mac rồi push, hoặc qua trình duyệt
  khi Manh cho quyền.
- GitHub web: mặc định giả vờ như **chưa đăng nhập**; chỉ khi Manh nói rõ cho quyền
  thì mới đăng nhập web và thao tác. (Ngoại lệ TransPeek-Windows: được tự đọc log CI,
  sửa code, đẩy commit, re-run tới khi có base chạy được như macOS.)
- **Khi ghi việc nợ phiên, ghi rõ session/chat nào và repo nào** (vd "Windows —
  TransPeek-Windows"), tránh chat khác áp nhầm sang repo sai.
- Manh viết sai chính tả thì **tự correct cho đúng** khi đưa vào app; để ý cả chữ
  hoa/thường. NGOẠI LỆ: slogan "Translate anywhere, Peek instantly!" — chỉ hoa T và P.
- Manh dùng từ kỹ thuật / tiếng Anh sai thì **báo hoặc sửa cho đúng ngay lúc đó**.
- Quyết định sản phẩm phải hỏi Manh trước, trừ khi anh liệt kê phương án và bảo Muse chọn.
- **Doc workflow phải sync cập nhật mỗi khi thay đổi workflow (Manh 17/11):** sửa `.github/workflows/*` hay cấu hình test/build thì cập nhật `docs/GIT-CI-BUILD-SETUP.md` trong cùng đợt, không dồn sang sau. (Gộp 1 doc duy nhất, Manh 2026-12-02 — trước đây là 2 doc trong 1 folder riêng.)

## 6. Tách module tính năng (mỗi tính năng 1 thư mục)

- Tính năng mới viết riêng thư mục/module, không nhét vào code chính/code
  dịch. Chi tiết + lý do: xem `ARCHITECTURE.md` §5 (nguyên tắc kiến trúc).

## 7. Về Manh

- Manh **không phải dân IT gốc, đang học, làm theo kiểu vibecode**. Giải thích bằng
  tiếng Việt đơn giản, ví dụ từ chính dự án, không dạy dồn dập. Vừa làm vừa dạy dần.
- Trả lời bằng tiếng Việt, ngắn, trực tiếp, cụ thể. Lần đầu nhắc thuật ngữ thì viết đủ,
  giữ nguyên từ kỹ thuật tiếng Anh (hash, certificate, ...), không dịch gượng.

## 8. Chọn phương án triển khai — đọc mã nguồn thật trước (Manh 2026-11-19)

- **Trước khi làm gì, đọc mã nguồn THẬT của dự án rồi mới chọn phương án
  triển khai tốt nhất.** Phương án phải dựa trên code đang chạy trong repo
  (cách code hiện tại viết, control/API nào đang dùng, hành vi thật của nó),
  không dựa trên trí nhớ về "thường thì làm thế này".
- **Không phụ thuộc hoàn toàn vào trí nhớ.** Trí nhớ chỉ là gợi ý.
  **Tra lại nhanh cho chắc** (mở file code, mở tài liệu chính chủ) với mọi
  thứ sẽ đưa vào code; **tra kỹ khi cần** (logic phức tạp, tên API/enum,
  hành vi quyết định chọn phương án nào, thứ đã từng sai).
- Dạng tổng quát của §4 (tra tên API/enum qua Microsoft Learn) và quy tắc
  tra mã/cú pháp từ nguồn chính thống.
- Bài học CI #189 (19/11): chọn ComboBox editable + `TextChanged` để lọc
  live 249 ngôn ngữ — từ trí nhớ kiểu WPF, không tra WinUI trước. WinUI
  ComboBox KHÔNG có `TextChanged` (chỉ có `TextSubmitted` khi Enter/mất
  focus), build đỏ. Tra mã nguồn/API thật trước thì đã chọn AutoSuggestBox
  ngay từ đầu.

## Cái đang ngon, ổn định thì để nguyên, tìm đường khác nối (Manh 21/11/2026)

- **Kinh nghiệm làm:** một phần của hệ thống đang chạy tốt, đã test kỹ thì
  KHÔNG sửa trực tiếp vào nó để thêm tính năng mới — sửa vào rất dễ làm vỡ
  logic đang ngon. Nối đường riêng: làm phần mới tách ra, rồi kích hoạt /
  dùng lại hành vi cũ qua callback có sẵn. Ví dụ (mac): icon giả trong Read
  mode — không sửa logic icon float hiện tại, làm icon giả y hệt, hover/click
  thì kích hoạt trigger vào icon hiện tại.
- Ghi đầy đủ hơn ở `ARCHITECTURE.md` §5 (nguyên tắc kiến trúc).

## 9. Sửa lặp nhiều lần không ra — thử 3-4-5 lần, tra cứu internet, hết cách mới dùng log chuẩn đoán (Manh 22/11/2026, SỬA 03/12/2026 02:37)

- **Bài học (bug che loa panel #149→#164, 17–22/11):** mò số (nâng min card 150→218, 6 vòng)
  + đoán nguyên nhân bằng trí nhớ không sửa được bug — mỗi lần đoán sai tốn 1 run CI + 1 lượt
  test của Manh. Chỉ khi có log số thật (outer/client/min/baseline) mới biết đúng chỗ thiếu.
- **Quy tắc (SỬA 03/12/2026):** một bug thì thử sửa trực tiếp trước (đọc code thật tìm nguyên
  nhân) **3-4-5 lần**. Vẫn không ra thì **tra cứu internet** (tài liệu chính chủ, hướng dẫn).
  Hết cách rồi mới dùng đến **viết log chuẩn đoán** (log số thật/trạng thái thật tại chỗ lỗi,
  ghi vào file log có đường mở từ tray/menu, không log bằng trí nhớ) — log là phương án cuối,
  không phải thứ chờ trước khi sửa. Kèm theo: (1) **bộ test** (test hồi quy cho logic trong
  Core; logic chỉ có ở UI thì checklist test tay rõ ràng); (2) **sự kiện bắt lỗi** (log +
  toast/crash log khi lỗi xảy ra, để lần sau có bằng chứng ngay); (3) **ghi bài học vào
  `TROUBLESHOOTING.md`** (triệu chứng, nguyên nhân gốc, cách sửa, giả thuyết đã bác) —
  KHÔNG ghi quá trình điều tra vào `CHANGELOG.md` hay `TASK_QUEUE.md` (Manh 12/12/2026).
  Doc tính năng chỉ sửa khi hành vi/spec thật thay đổi.
- **Vai trò từng doc, không file nào làm bãi chứa (Manh 12/12/2026):**
  `DECISIONS.md` ghi quyết định đã chốt + lý do (riêng, không nhét vào
  `ARCHITECTURE.md` — file đó chỉ mô tả hệ thống hiện tại);
  `CHANGELOG.md` chỉ ghi cái gì đã thay đổi, mỗi mục 1–2 dòng;
  `TASK_QUEUE.md` chỉ chứa việc đang mở / chờ Manh / nợ làm sau, việc
  đóng rồi thì xoá khỏi queue; feedback test và log crash thô KHÔNG
  ghi vào doc, xử lý xong là xong, chỉ bài học bug khó mới vào
  `TROUBLESHOOTING.md`. Bug thường sửa 1 lần xong: commit message +
  1 dòng CHANGELOG là đủ.
- **Áp dụng mọi repo** (Manh 22/11/2026, cập nhật 03/12/2026 cho cả Win + Android): rule này
  có trong AGENTS.md của TransPeek (mac), TransPeek-Windows, SeekZip, SeeLess + AGENTS.md
  chung của Muse — agent mới vào repo nào cũng đọc được ngay, không học lại từ đầu.

## 10. Doc trạng thái cập nhật cùng đợt với việc — không để cũ (Manh 09/12/2026)

- **Bài học (từ repo mac):** quy tắc 17/11 "docs cập nhật theo sát dự án" chỉ được áp
  cho doc tính năng + workflow — còn doc trạng thái (`TASK_QUEUE.md`, `MASTER_PLAN.md`,
  `PROJECT_STATE.md`, `AI_CONTEXT.md`, `CHANGELOG.md`) không ai đụng, nên sau 21/11
  chúng cũ dần trong khi dự án chạy tiếp (bên mac: TASK_QUEUE + MASTER_PLAN vẫn ghi
  v0.1.10/CI341, AI_CONTEXT vẫn ghi v0.1.3 + M2 chưa làm + cổng `[build-app]`; bên
  Windows cũng vậy: PROJECT_STATE vẫn ở 22/11/Build #238, MASTER_PLAN vẫn ghi bug che
  loa đang mở trong khi đã sửa xong + Manh test #250 OK 24/11). Không CI nào kiểm tra
  doc nên cũ là cũ lặng — phải cập nhật bằng tay, cùng đợt với việc.
- **Quy tắc:** sau mỗi lần release (đổi version), xong 1 milestone, hoặc gộp 1 PR lên
  main, cập nhật NGAY trong cùng đợt: `TASK_QUEUE.md` (xoá việc đã xong khỏi
  queue, sửa ĐANG LÀM — Manh 12/12/2026: queue không làm kho lưu trữ việc đã đóng),
  `MASTER_PLAN.md` (version + lộ trình), `PROJECT_STATE.md` (ảnh chụp
  nhanh), `AI_CONTEXT.md` (dòng version), `CHANGELOG.md` (1–2 dòng thay đổi).
  Quyết định mới chốt thì ghi vào `DECISIONS.md` cùng đợt.
  "Xong việc" = code + doc trạng thái đều xong; chưa cập nhật doc trạng thái thì chưa
  gọi là xong.
- **Đổi kiến trúc / spec / UI-UX thì cập nhật doc liên quan theo cùng đợt:** đổi kiến
  trúc → `ARCHITECTURE.md`; đổi spec/quyết định → doc tính năng + `DECISIONS.md` /
  `MASTER_PLAN.md`; đổi UI/UX → doc UX (`UI_DESIGN.md`, doc UX của tính năng đó) +
  `STRUCTURE_MAP.md` nếu thêm doc mới. Mục đích: tránh missed, tránh code phân mảnh
  mà doc lệch nhau.
- **Khi Manh hỏi về trạng thái** ("có cái này không?", "làm tới đâu rồi?", "cái này
  xong chưa?"): ĐỌC doc trạng thái trong repo TRƯỚC (`TASK_QUEUE` / `MASTER_PLAN` /
  `PROJECT_STATE` / `CHANGELOG`), rồi mới trả lời theo những gì doc ghi. Nếu doc
  và trí nhớ lệch nhau thì NÓI RÕ là lệch + sửa doc ngay — không trả lời từ trí
  nhớ rồi để doc cũ tiếp.

## Liên kết

- [Bối cảnh AI](AI_CONTEXT.md)
- [Trạng thái dự án](PROJECT_STATE.md)
- [Bản đồ docs](STRUCTURE_MAP.md)
- [Panel UX (CHỐT)](UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md)

## New features — research first, then build the best approach (Manh 2026-12-12, all repos)

For every feature, small, medium, or large (the agent judges the size):
do not invent an approach from memory. Check the internet first, or do
proper research (write a doc comparing options when needed), then pick
the best approach and build that. Inventing first means many test/fix
rounds, then researching and rebuilding anyway — double the work.

- Small, clear feature with a native control/API: a quick check of the
  official reference is enough.
- Medium/large feature, or a problem with several known approaches:
  research properly and record the comparison in docs before coding.
- Lesson: auto-switch for short alternating words — hand-invented
  per-word rules missed lone English words through many test rounds;
  research found sequence labelling (Viterbi scoring), which worked
  immediately and was proven better by live logs.
