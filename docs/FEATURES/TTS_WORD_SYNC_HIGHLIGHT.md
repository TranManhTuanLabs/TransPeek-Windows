# TTS Word-Sync Highlight — highlight từ/câu theo giọng đọc

**Trạng thái (27/11): SPEC — chưa làm code.** Mirror spec mac
`docs/FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` (commit `ec7c452c`,
https://github.com/TranManhTuanLabs/TransPeek/commit/ec7c452cd43d9fb74a0c180f86ce12f9a7dbac80).
Nguồn research dùng chung ở repo mac:
`docs/RESEARCH/tts-speechify-naturalreader/recommendation.md` (§3, §8–§9)
và `rsvp-report.md` §6.5. Spec này viết cho Windows (WinRT, không SAPI
Desktop, `MediaPlayer` riêng mỗi surface) — chỗ nào khác mac thì ghi rõ.

## 1. Phạm vi

**Tên gọi (Manh 2026-11-27): "Reader RSVP" (trình đọc RSVP).** Cửa sổ
Full + panel Lite + cửa sổ Nghỉ đều là các mặt của cùng 1 trình đọc
RSVP — cùng 1 engine (`RsvpEngine`) + cùng 1 ViewModel
(`RsvpReaderViewModel`), chỉ khác chỗ hiển thị. Tên "Fast Read" trên
giao diện (menu tray, Settings) giữ nguyên — đó là tên tính năng người
dùng thấy; "Reader RSVP" là tên khái niệm trong docs/code. Trình đọc
file local (PDF/doc/TXT/MD, bước 3) sau này cũng là 1 mặt của cùng
Reader RSVP này, không phải trình đọc khác.

**Làm:** 1 component chung cho mọi mặt đọc — highlight từ/câu theo giọng
đọc, dùng chung cho **cửa sổ Full + panel Lite + cửa sổ Nghỉ** (cả 3 đều
dùng chung `RsvpReaderViewModel`, nên 1 component là đủ — không làm 2–3
bản riêng).

**Kiến trúc highlight (Manh 2026-11-27): 1 mô hình chung + 2 cách vẽ
riêng.** Highlight trong Reader RSVP và highlight overlay trên trang
(bước 2, đọc nối tiếp) **dùng chung mô hình** — cùng 1 trạng thái (từ/
câu/cụm/block nào đang đọc), cùng bảng màu + các lớp (§2, đã chốt theo
Speechify), cùng luật (pause thì giữ highlight, hết unit thì gỡ). Nhưng
**cách vẽ tách riêng**, vì 2 chỗ vẽ khác nhau về bản chất:
- Reader RSVP: chữ là của mình, tự vẽ chữ nên tô highlight trực tiếp
  lên chữ được — chính xác, không cần UIA, không cần cửa sổ overlay,
  cuộn thì chữ cuộn theo.
- Overlay trên trang: chữ là của app khác (Word/Edge/Chrome), không sửa
  được chữ của họ nên phải vẽ 1 cửa sổ overlay trong suốt đè lên trên,
  vị trí lấy qua UIA (rect — xem khái niệm ở §3). Rect có thể lệch/thiếu
  tùy app, phải ẩn khi cuộn và lấy lại rect.
Hệ quả: **trải nghiệm giống nhau** (cùng màu, cùng luật pause/hết —
người dùng chỉ thấy highlight đi theo giọng, không phân biệt là trong
Reader hay trên app khác); **trình bày nhìn giống nhau** (cùng màu, cùng
lớp) nhưng **độ chính xác khác nhau** (trong Reader luôn chính xác vì chữ
của mình; trên app khác phụ thuộc UIA). Khi làm highlight cho trình đọc
file local (bước 3) thì nối vào mô hình chung này, không viết hệ
highlight mới.

**Ngoài phạm vi:**
- Trình đọc file local (PDF/doc/TXT/MD) — đó là bước 3 (chỉ đọc file
  local), làm sau, riêng. (Nhưng khi làm thì là 1 mặt của Reader RSVP,
  dùng chung mô hình highlight ở trên — xem đoạn kiến trúc.)
- Highlight trên panel dịch — panel dịch là chỗ xem bản dịch, không phải
  mặt đọc; không highlight ở đó.
- Đọc PDF là Pro (chốt 23/11); Word/Md free hay Pro chưa quyết — không
  thuộc spec này.
- **Overlay highlight trên trang (đọc nối tiếp / chaining) — bước 2,
  chưa làm trên Windows.** Bên mac overlay này đã có sẵn
  (`ReadingIndicatorOverlay` — highlight câu/từ theo giọng ngay trên
  trang đang đọc, qua `ContinuousSpeakController` + `onWordRange`).
  Trên Windows chưa có overlay nào trên trang: click-to-listen hiện chỉ
  đọc 1 unit rồi dừng, chưa tự tìm block tiếp theo. Bước 2 sẽ làm sau,
  riêng (kế hoạch thử bên mac: `docs/RESEARCH/tts-speechify-naturalreader/step2-trial-plan.md`
  trong repo mac — research dùng chung, không copy sang Windows).
  Spec này chỉ định nghĩa highlight cho **mặt đọc** (Full/Lite/Nghỉ);
  khi bước 2 làm thì overlay trên trang dùng chung **mô hình highlight**
  ở trên (trạng thái + bảng màu + luật — xem đoạn kiến trúc).

## 2. Hành vi (đã chốt theo research + luật loa)

- **Từ hiện tại + câu hiện tại highlight theo giọng.** Khi giọng đang đọc
  từ nào thì từ đó sáng; câu chứa từ đó sáng ở lớp nhạt hơn. Highlight
  đi theo giọng, không đi ngược lại (giọng dẫn, mắt theo).
- **Pause GIỮ highlight ở từ đang dừng** — không gỡ như NaturalReader.
  User nhìn thấy đang dừng ở đâu, resume nhìn rõ ngay (cùng luật loa
  26/11: pause giữ nguyên highlight ở từ dừng).
- **Hết unit → gỡ highlight**, reset vị trí về đầu (cùng luật loa: hết
  unit thì stop tự động).
- **Resume tiếp tục từ chỗ dừng** — không đọc lại từ đầu unit, không nhảy
  về đầu (cùng luật loa 26/11: đang pause bấm resume thì đọc tiếp đúng
  chỗ dừng).
- **Màu — 6 lớp theo mac, đã chốt (Manh 2026-11-27), lấy từ Settings
  "Highlight colors", không hardcode màu mới trong spec này.** Mặc định
  (fill mờ 0.30 để chữ đọc được; vạch + gạch chân đặc 1.0):
  từ `#5666F0` (chàm Speechify), câu `#ABB3FE` (tím nhạt Speechify),
  cụm `#FFC2D1` (hồng nhạt), đoạn `#BFF2B3` (xanh lá nhạt),
  vạch dọc `#8CBFFF` (xanh dương nhạt, 1.75 pt), gạch chân `#5666F0`
  (chàm, như màu từ, 2.5 pt). **Mặc định chỉ bật từ + gạch chân** —
  câu, cụm, đoạn, vạch đều TẮT (Manh muốn lần đầu hiện ít nhất, user tự
  bật thêm). Chi tiết đầy đủ (bảng màu, thứ tự hàng, "Line follows",
  ẩn lúc cuộn, popover "How it works"): xem
  `../UI/UX_DESIGN/HIGHLIGHT_COLORS_UX_SPEC.md`.
  (Sửa 27/11: bảng màu cũ trong spec này — "4 lớp pastel, từ tím nhạt,
  câu vàng nhạt" theo bản thử overlay nhánh `feature/continuous-reading`
  — đã lỗi thời; từ + câu nay theo Speechify, xem bảng trên.)
- **Tắt loa (speaker OFF) thì không highlight** — Read chạy bằng đồng hồ
  WPM im lặng thì chỉ có focus RSVP (chữ cam ORP pivot) như hiện tại,
  không thêm highlight từ/câu.
- **Highlight đi theo giọng (follow):** khi giọng sang từ ở slide/dòng
  khác thì focus + highlight chuyển theo tới slide/dòng chứa từ đó
  (auto-scroll/follow, không để highlight chạy ra ngoài màn hình).
  Style 1: chuyển slide chứa từ; Style 2: chuyển dòng chứa từ.
- **Tốc độ:** highlight chạy theo tốc độ giọng (0.5x–4x, chung control
  WPM/speed sau này). Ở tốc độ cao, khoảng lặng ở dấu phẩy có thể không
  co lại theo tốc độ (xem §4) — highlight vẫn chờ giọng, không tự chạy
  trước.

## 3. Cơ chế Windows — highlight theo CÂU là baseline, highlight theo TỪ chưa chốt

**Đây là điểm Windows khác mac nhiều nhất — đọc kỹ trước khi hứa.**

- **WinRT `SpeechSynthesizer` KHÔNG có word-boundary callback.**
  `SystemSpeechService` chỉ có `SpeechEnded` (từ `MediaPlayer.MediaEnded`)
  — biết khi nào hết 1 lượt đọc, không biết giọng đang ở từ nào. Mac có
  `willSpeakRangeOfSpeechString` miễn phí (word-range), Windows không có
  tương đương. Vì vậy:
- **Baseline an toàn: highlight theo CÂU (cụm-câu).** Code hiện tại đã đọc
  theo cụm-câu: `RsvpReaderViewModel` tách text bằng
  `RsvpEngine.BuildPhrases(text)` (cap ~20 từ/cụm, xem §4) rồi đọc từng
  cụm qua `SpeakCurrentPhraseAsync()` — cụm nào đang đọc thì biết rõ, nên
  highlight được cụm/câu hiện tại mà không cần callback từng từ.
- **Highlight theo TỪ: CHƯA CHỐT, cần spike trước.** Chỉ làm khi spike
  chứng minh được 1 trong các cách sau (theo thứ tự ưu tiên):
  1. **Cloud TTS có speech marks** (kiểu NaturalReader: audio + marks
     thời gian từng từ, poll mỗi 50 ms; hoặc Azure AI Speech timepoints
     — mac đã phân tích SwiftRead dùng cách này). Cần spike: giọng cloud
     nào, giá, độ trễ, có ổn định không.
  2. **Cách khác** (nếu có) — spike phải chứng minh được bằng code chạy
     thật, không đoán.
  - **ĐỪNG hứa highlight theo từ trên Windows trước khi spike xong.**
    Research (§9) đã cảnh báo: đừng chốt UI highlight-từ trên Windows
    trước khi spike xong.
- **Không bịa range, không ước lượng thời gian từ.** Không có word-range
  thì không highlight từ — chỉ highlight câu/cụm hiện tại theo nhịp
  utterance (xem fallback ở §3 mac: provider không có word-range thì
  chỉ highlight câu/slide). Không tự tính thời gian từng từ để "đoán"
  từ đang đọc.
- **Component bám vào `RsvpReaderViewModel`, không bám từng
  `MediaPlayer`.** Mỗi mặt đọc có 1 `SystemSpeechService` + 1
  `MediaPlayer` RIÊNG (đã sửa "1 giọng" ở commit `4fefa60e`: App phối hợp
  qua `PauseAnyReading()` + event tĩnh `SpeechStarting` để chỉ 1 giọng
  phát tại 1 thời điểm). Highlight phải đi theo ViewModel chung (nơi biết
  cụm hiện tại + vị trí đọc), không đi theo từng MediaPlayer riêng — nếu
  không sẽ có 3 highlight lệch nhau.
- **Đọc theo cụm đã có sẵn — dùng lại, không viết lại.**
  `UsePhraseSpeech` (loa bật + có speaker + `ProGate.WordSyncEnabled`)
  đã đọc theo cụm; component highlight chỉ cần biết "cụm hiện tại là cụm
  nào + từ nào trong cụm (nếu có word tracking)".

### Khái niệm cần biết (để hiểu các mục spike)

- **Rect (khung hình chữ nhật):** vị trí chính xác của 1 từ/câu/cụm trên
  màn hình — gồm tọa độ x, y (góc trái-trên) + chiều rộng + chiều cao.
  Muốn tô highlight lên 1 từ thì phải biết chính xác rect của từ đó;
  không biết rect thì không tô đúng chỗ được, dù biết giọng đang đọc
  tới từ nào.
- **UIA (UI Automation):** bộ công cụ của Windows cho phép app mình hỏi
  app khác "đoạn text này nằm ở khung nào trên màn hình?" — qua
  `TextPattern.GetBoundingRectangles()`. Bên mac, công cụ tương đương là
  AX (`AXBoundsForRange`). UIA là cách duy nhất trên Windows để lấy khung
  của từ/câu/cụm trong app khác (Word, Edge, Chrome...).
- **Speech marks / timepoints:** mốc thời gian từng từ do dịch vụ TTS
  cloud trả về — cho biết từ nào bắt đầu/kết thúc lúc nào trong audio.
  Đây là cách biết giọng đang đọc tới từ nào, vì WinRT không có
  word-boundary callback (xem đầu §3). Azure AI Speech gọi là
  "timepoints"; NaturalReader gọi là "speech marks" (audio + marks,
  poll mỗi 50 ms).
- **Vì sao spike phải thử trên Word/Edge/Chrome:** không phải app nào
  cũng trả rect từ đúng. Word và Edge trả khung từ khá chuẩn; Chrome
  (và app Electron) chỉ trả một phần — có lúc trả khung của cả đoạn thay
  vì từng từ, hoặc không trả gì. Nên spike phải thử thực tế trên từng
  app: app nào cho rect từ chính xác thì mới vẽ highlight từ trên app đó
  được; app nào không cho thì rơi về chỉ tô cả đoạn (như mac).
- **Spike này để sau** — làm khi tới giai đoạn TTS Pro nhúng engine giọng
  AI trả phí (Manh 2026-11-27), chưa làm bây giờ.

## 4. Dấu phẩy — tách theo cụm-câu, cap ~20 từ, không tách ở mọi phẩy

(Nguồn: `rsvp-report.md` §6.5 — bổ sung 22/11/2026 từ báo cáo của Manh:
audio read-along chưa tốt vì dấu phẩy ngắt nhịp.)

- **Không tách utterance ở mọi dấu phẩy.** Đoạn phẩy dày (cách nhau chỉ
  4–6 từ lại có phẩy) mà tách ở mọi phẩy thì mỗi utterance chỉ 4–6 từ,
  càng nhiều khoảng lặng nối utterance, nghe càng rời rạc ("nói 4–6 từ,
  ngắt, nói 4–6 từ, ngắt").
- **Tách theo cụm-câu, cap ~20 từ** — đúng như `RsvpEngine.BuildPhrases`
  đang làm: cụm kết thúc ở cuối câu/mệnh đề/cuối đoạn. Phẩy chỉ là pause
  NHẸ bên trong cụm, không phải điểm tách.
- **Không mẫu nào chỉnh được pause ở dấu phẩy trong audio TTS** — tất cả
  (SwiftRead, Speechify, NaturalReader) đều để giọng tự ngắt theo prosody.
  Cái kiểm soát được là timing hiển thị và việc tách highlight khỏi nhịp
  audio (timepoints + poll 50 ms) để khoảng lặng không làm kẹt highlight.
- **Cần test nghe thật trước khi chốt số:** nghe cùng đoạn ở 1x vs 2x/4x,
  xem pause ở phẩy có dài bất thường không; thử 2 giọng khác nhau (pause
  prosody khác nhau theo giọng).

## 5. Pro gate — hiện tại MỞ, đổi sang Pro cần Manh chốt riêng

- **Trạng thái hiện tại (27/11): `ProGate.WordSyncEnabled = true`**
  (`RsvpReaderViewModel.cs`) — word-sync **KHÔNG bị khóa** trên Windows
  lúc này. Loa đọc theo cụm (`UsePhraseSpeech`) đang chạy với gate mở.
- **Theo plan Pro nội bộ, TTS word-sync nằm trong nhóm Pro** (cùng với
  API dịch AI, API TTS, Fast Read đọc file, Speech cùng Fast Read,
  Window Read chọn theme/font). Nhưng đó là plan — **đổi gate sang Pro
  cần Manh chốt riêng**, không tự khóa lặng lẽ. Khi Manh chốt, đổi
  `WordSyncEnabled` thành false cho bản free và mở khi có Pro; free giữ
  nguyên core hiện tại.
- **Không trình bày word-sync như đã có sẵn** khi viết README/marketing
  (cùng quy tắc 26/11: 2 tính năng đang làm dở — giọng AI + word-sync
  highlight block text — không được ghi như đã ship).

## 6. Chưa chốt / cần spike (liệt kê rõ — không đoán)

1. **Cơ chế highlight theo từ trên Windows** — cloud TTS nào (Azure?
   Google? khác?), speech marks/timepoints có ổn định không, giá, độ trễ.
   Spike phải chạy thật trước khi chốt.
2. ~~**Màu highlight chính xác**~~ — **ĐÃ CHỐT 27/11** (bỏ khỏi danh sách
   spike): 6 lớp theo Speechify + pastel, xem §2 và
   `../UI/UX_DESIGN/HIGHLIGHT_COLORS_UX_SPEC.md`. Windows không tự đặt
   màu khác.
3. **Highlight theo câu có đủ cho v1 không, hay bắt buộc phải có highlight
   theo từ mới ship?** — Manh quyết sau khi xem spike.
4. **WinRT có tôn trọng SSML `<break>` không** — nếu có thì chỉnh pause ở
   phẩy ngay trong 1 utterance mà không cần tách (cần test nhỏ; mac cũng
   chưa kiểm chứng `AVSpeechUtterance(init?(SSMLRepresentation:))`).
5. **Hành vi highlight ở tốc độ 2–4x** — pause ở phẩy có co lại theo tốc
   độ không, hay vẫn dài làm highlight "đứng hình" (xem §4, cần test nghe).
6. **Highlight ở cửa sổ Nghỉ** — cùng component chung (vì dùng chung
   ViewModel) hay có khác biệt gì khi đang đếm ngược.
7. **Component chung phím/focus (`feature/shared-read-focus`)** — làm trước
   word-sync; event `SpeechStarting` (tĩnh, thêm 27/11 cho luật 1 giọng)
   và event `PlayingStarted` (dự kiến cho shared-read-focus) có dùng chung
   hay tách riêng cho rõ — quyết lúc làm shared-read-focus, không quyết ở
   spec này.
8. **Bước 2 — đọc nối tiếp + overlay trên trang** — chưa làm trên Windows
   (xem §1). Khi làm: chaining qua `SpeechEnded` (hết 1 block → hit-test
   UIA 1 điểm ngay dưới khung block vừa đọc để tìm block tiếp theo, như
   Model A bên mac); khung từ/câu/cụm lấy qua
   `TextPattern.GetBoundingRectangles()` (UIA) thay cho `AXBoundsForRange`
   bên mac — app nào không cho khung thì rơi về chỉ tô cả đoạn (như mac).
   Kế hoạch thử bên mac là research dùng chung, không copy sang Windows.
9. **Tự cuộn trang theo giọng (auto-scroll)** — để sau (Manh 2026-12-01,
   ghi chú dùng chung 2 repo): đọc tới đoạn nằm ngoài màn hình thì tự
   cuộn trang để highlight không trôi khỏi tầm nhìn. Chưa tìm khả năng
   làm (UIA `ScrollIntoView`? cuộn theo khung đoạn?) và chưa quyết có nên
   làm không (rủi ro giật / cướp cuộn của user). Ghi chú bên mac:
   `docs/RESEARCH/tts-speechify-naturalreader/step2-trial-plan.md` §1/§6.

## 7. Đánh giá SwiftRead — nối tiếp hay đập đi xây lại (Manh 2026-11-29)

Nguồn: báo cáo SwiftRead (`docs/RESEARCH/tts-speechify-naturalreader/swiftread-apk-read-tts-report.md`
§11.10, repo mac — research dùng chung, không copy sang Windows). Đánh giá theo **code Windows
thật** (main `6dafbc2f` + nhánh `feature/continuous-listen` `ad7bf8cc`), từng mục trả lời
**nối tiếp được hay phải đập đi xây lại + giữ cái gì, viết lại cái gì, file/hàm nào**.
Đánh giá riêng 2 ngữ cảnh, không gộp: **(A) highlight trên trang (ngoài reader)** — không có
timer WPM, giọng là đồng hồ; **(B) trong reader (Full/Lite/Nghỉ)** — có timer WPM (RSVP).
Mục (6) bấm vào từ thì nhảy tới từ đó — **ĐÃ CHỐT không làm trong reader** (trong reader
quét/tra từ luôn trong trình đọc được); mục 6 chỉ áp cho trên trang.

### 7.1 Kết luận nhanh

| Mục | Trên trang (A) | Trong reader (B) |
|---|---|---|
| (1) WordPlayer 1 interface + 2 driver | **TIẾP TỤC** | **TIẾP TỤC** |
| (2) Part + timepoints | **KHÔNG ÁP DỤNG (on-device)** | **TIẾP TỤC** |
| (4) Tokenize trước, map chỉ số token | **TIẾP TỤC** | **TIẾP TỤC** |
| (5) Cloud hay on-device đều được | **TIẾP TỤC** | **TIẾP TỤC** |

Không mục nào phải đập đi xây lại. Bên mac kết luận giống hệt (mac
`docs/FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` §7, commit `d68f8cc`).

### 7.2 (1) WordPlayer — TIẾP TỤC cả 2 nơi

**Trong reader (B) — TIẾP TỤC.** Hai driver đã có sẵn, chung 1 engine, chung 1 vị trí:
- Engine: `RsvpReaderViewModel` (`src/TransPeek/FastRead/RsvpReaderViewModel.cs`) — 1 ViewModel
  chung cho Full + Lite + Nghỉ, giữ vị trí đọc (slide/dòng/cụm hiện tại).
- Driver TTS (giọng là đồng hồ): `RestartPacing()` chọn đường giọng khi `UsePhraseSpeech`
  (loa bật + có speaker + `ProGate.WordSyncEnabled`) — `SpeakCurrentPhraseAsync()` đọc 1 cụm,
  `OnSpeechEnded` → `AdvanceAfterSpeechEnded()` sang cụm tiếp theo, focus nhảy theo tới
  slide/dòng chứa cụm đó (`SlideIndexForWord` / `LineIndexForWord`).
- Driver visual (timer WPM): cùng `RestartPacing()` chọn đường timer khi loa tắt —
  `_timer` theo `CurrentUnitDelay` (slide delay / line delay), vị trí vẫn là slide/dòng
  hiện tại. Timer path "không bị động tới bởi sound path" (comment trong code) — đọc im
  lặng giữ nguyên như hôm nay.
- **Giữ:** `RsvpReaderViewModel` (engine + `RestartPacing` + chuyển cụm), `RsvpEngine`
  (Words/Slides/Phrases, xem §7.4), `SystemSpeechService` (WinRT), luật 1 giọng
  (`SpeechStarting` + `PauseAnyReading()`).
- **Viết thêm (không viết lại):** 1 interface `WordPlayer` + 1 con trỏ từ
  (`CurrentWordIndex`) mà cả 2 driver cùng cập nhật — hiện driver TTS cập nhật vị trí
  ở mức **cụm** (cụm hiện tại → slide/dòng), driver timer ở mức **slide/dòng**; chưa
  driver nào theo dõi từng từ. Style 1 (RSVP), Style 2 (Basic Reading) và cửa sổ Nghỉ
  đã là 3 cách hiển thị cùng 1 vị trí đó — đúng pattern "3 chế độ, 1 vị trí".
  **ĐÃ LÀM bước 1 (nhánh `feature/wordplayer-tokenize`, 29/11 — code local, chưa
  đẩy, chờ Build map xanh):** `IWordPlayer` + `WordPlayer` mới (Core:
  `IWordPlayer.cs`, `WordPlayer.cs`) — 1 con trỏ `CurrentWordIndex`, 2 driver
  (timer + loa) qua 2 interface `IWordPlayerClock` / `IWordPlayerSpeaker`,
  test `WordPlayerTests` bằng đồng hồ/loa giả (timer nhảy từng slide/dòng,
  loa nhảy từng cụm, pause giữ đúng từ, seek, stale-ended bỏ qua, loa lỗi
  rơi về timer). Chưa nối vào ViewModel (bước 2/3 mới nối).
  **ĐÃ LÀM bước 2–5 (29/11 ~22:36, 1 lần đẩy theo lệnh Manh "hoàn thiện đến
  cuối, anh test 1 bản thôi" — các bước gộp chung 1 commit + 1 bản, không
  tách commit từng bước như quy tắc mặc định):** nối cả 2 đường vào
  `RsvpReaderViewModel` — adapter `DispatcherTimerClockAdapter` (timer)
  + `SystemSpeechPlayerAdapter` (loa, SpeechEnded marshal về UI thread);
  ViewModel chỉ còn theo con trỏ (`WordAdvanced` → `FollowWord`) và
  không còn `AdvanceSlide` / `AdvanceLine` / `SpeakCurrentPhraseAsync`
  / `OnSpeechEnded` / `RestartPacing` riêng; pause giữ đúng từ nên
  resume đọc tiếp từ đúng từ đã dừng (bước 4 tự có nhờ con trỏ chung);
  dọn code trùng (bước 5) trong cùng đợt. Public API của ViewModel
  không đổi (SeekTo vẫn nhận chỉ số slide/dòng, các host không sửa).
- **Lưu ý về "1 luồng audio liền mạch":** trên device (WinRT) giọng reader hiện là
  **1 utterance/cụm** (mỗi `SpeakAsync` là 1 lần tổng hợp + 1 stream MediaPlayer mới),
  không phải 1 stream liền cho cả bài — nhưng đó là cách duy nhất có vị trí trên
  device (WinRT không có word-boundary callback, xem §3). Muốn 1 stream + con trỏ từ
  chính xác thì phải dùng cloud (timepoints) — xem §7.3 và §7.5. Không ép 1 utterance
  cho cả bài trên device (mất vị trí, lại phải ước lượng thời gian — spec §3 cấm).

**Trên trang (A) — TIẾP TỤC.** Chưa có WordPlayer, nhưng các mảnh đã có sẵn:
- Engine/position: `ContinuousListenChain` (`src/TransPeek.Core/ContinuousListen/`,
  nhánh `feature/continuous-listen`) — pure, giữ đoạn vừa đọc (`CurrentParagraph`:
  text + rect), ngôn ngữ, trạng thái active; `AcceptCandidate` / `IsNewParagraph` /
  `CanChain` quyết định đoạn tiếp theo. Đây chính là mô hình vị trí của WordPlayer
  ở mức đoạn — chỉ cần thêm con trỏ từ bên trong đoạn.
- Driver TTS: `App.StartClickToListenAsync` + `_iconSpeech.SpeakAsync` (WinRT, 1
  utterance cho text đã chọn/hover); `OnIconSpeechEnded` → `_listenChain.AdvanceAsync()`
  probe UIA đoạn tiếp theo. Giọng đã là đồng hồ (không có timer WPM trên trang).
- **Trên trang KHÔNG cần driver visual riêng** — driver visual chỉ để đọc im lặng
  bằng timer WPM trong reader; trên trang giọng là đồng hồ duy nhất, chỉnh tốc độ
  nằm trong chính driver TTS (xem §7.9).
- **Tốc độ giọng trên trang vẫn chỉnh được** — "không có timer WPM" không có nghĩa
  là không chỉnh được tốc độ: `SystemSpeechService.SpeakAsync` đặt `SpeakingRate`
  theo `App.Settings.SpeechRate` (0.5–4.0, mặc định 1.0); `_iconSpeech` trên trang
  dùng chung service này nên tốc độ đổi theo Settings → TTS → Default Speech Rate,
  áp dụng từ utterance tiếp theo (mỗi đoạn là 1 utterance mới). Vì giọng là đồng hồ
  nên đổi tốc độ thì cả giọng lẫn highlight đều chạy nhanh/chậm theo. Điểm khác
  thật giữa 2 nơi là **đồng hồ dẫn dắt** (giọng vs timer WPM), không phải có/không
  có chỉnh tốc độ — nên 2 ngữ cảnh vẫn đánh giá riêng, không gộp làm 1. Lưu ý
  khác mac: Windows **chưa có panel nhanh chỉnh tốc độ trên indicator** (mac có
  1x/1.2x/1.5x/2x trên indicator) — chỉ có Settings → TTS và SpeedSlider trong
  reader; đó là thiếu sót UI, không phải thiếu khả năng.
- **Giữ:** `ContinuousListenChain` (state + probe offsets [4,24,48,80]pt + `CanChain`),
  `BlockTextHoverService` (probe UIA lấy đoạn + rect), `App` (chain flow +
  `OnIconSpeechEnded`), `SystemSpeechService`.
- **Viết thêm (không viết lại):** interface `WordPlayer` bọc chain + speech lại;
  con trỏ từ trong đoạn đang đọc; **cửa sổ overlay** để vẽ highlight (chưa có trên
  Windows — xem §1, bước 2): rect từ lấy qua UIA `GetBoundingRectangles()`.

### 7.3 (2) Part + timepoints — trên trang KHÔNG ÁP DỤNG với TTS on-device hiện tại, trong reader TIẾP TỤC

**Trên trang (A) — KHÔNG ÁP DỤNG với TTS on-device hiện tại** (giống mac —
"không bao giờ" đã sửa thành "không áp dụng với on-device", xem §7.9). Chia part
theo text thì làm được trên trang (đó là mục (4) — `BlockTextHoverService` đã lấy
được đoạn/câu qua UIA, tokenize ra là có part); nhưng **prefetch + timepoints
không có ý nghĩa với TTS on-device**: WinRT tổng hợp tức thì, local, miễn phí;
vị trí từ đã có live qua UIA rects (Windows highlight theo câu vì WinRT không có
callback từng từ — xem §3); prefetch thì cần cầm cả tài liệu trước, còn text trên
trang chỉ khám phá dần từng block khi đọc (chain probe đoạn tiếp theo chỉ khi đoạn
hiện tại đọc xong). Ép part + prefetch vào đây là đập đi xây lại mà không có lợi
gì. Hình dạng đúng trên trang đã có sẵn: mỗi đoạn là 1 utterance riêng (chain đọc
hết đoạn rồi probe đoạn tiếp) — đó chính là mức "part" của trên trang, chỉ là part
được phát hiện live chứ không cắt trước. **Timepoints chỉ có ý nghĩa khi nào
on-page dùng cloud** (chưa có trong kế hoạch — Pro cloud chỉ trong reader); lúc
đó làm được dạng giới hạn (block hiện tại + block tiếp theo làm part), quyết riêng
sau.

**Trong reader (B) — TIẾP TỤC.** Text reader đã biết toàn bộ từ đầu (`LoadText`),
nên cắt part được — và **part đã có sẵn: chính là cụm** (`RsvpPhrase`, xem §7.4):
`RsvpEngine.BuildPhrases` cắt text thành cụm ≤ 20 từ, kết thúc ở cuối câu/mệnh đề/
cuối đoạn, mỗi cụm mang `StartWordIndex` + `WordCount` — đúng định nghĩa part theo
token của SwiftRead (mỗi part = 1 đơn vị audio + vị trí bắt đầu).
- On-device (WinRT): **không cần** part + timepoints — WinRT không trả timepoints,
  và utterance/cụm hiện tại đã cho vị trí ở mức cụm; tổng hợp trước cụm tiếp theo
  trên device cũng không thêm gì (tổng hợp local nhanh, khoảng lặng giữa cụm đã là
  pause tự nhiên).
- Cloud (Azure): thêm 1 driver cloud **bên cạnh** đường WinRT hiện có — mỗi cụm
  (hoặc vài cụm gộp) = 1 lần gọi Azure → audio + timepoints; phát audio tới đâu,
  con trỏ từ chạy theo timepoints tới đó; tổng hợp trước 2–3 part sắp tới (xem
  quy tắc chi phí §7.6).
- **Giữ:** `BuildPhrases`, `_phrases`, `PhraseIndexForWord`, luồng chuyển cụm
  (`SpeakCurrentPhraseAsync` → `AdvanceAfterSpeechEnded`).
- **Viết thêm:** driver cloud (audio part + timepoints + prefetch 2–3 part) —
  không sửa đường WinRT.

### 7.4 (4) Tokenize trước, map chỉ số token — TIẾP TỤC cả 2 nơi

**Trong reader (B) — TIẾP TỤC, đã có ~80%.** Reader đã tokenize toàn bộ text
thành từ + map chỉ số từ ngay từ đầu — chỉ chưa gom thành 1 `TokenIndexMap`
thống nhất:
- Tokenize: `RsvpEngine.Build()` → `RsvpDocument.Words` (danh sách từ, có chỉ số);
  `SplitParagraphs` / `SplitWords` tách theo whitespace (Core, đã unit-test).
- Map từ → slide: `RsvpSlide.StartWordIndex` + `RsvpEngine.SlideIndexForWord(doc,
  wordIndex)`. Map từ → cụm: `RsvpPhrase.StartWordIndex` + `WordCount`
  (`BuildPhrases`, cap 20 từ). Map từ → dòng: `BuildLines` (dòng ≤ 12 từ) +
  `LineIndexForWord` (ViewModel). Vị trí hiện tại đã tính bằng chỉ số từ:
  `CurrentWordIndex` (slide đầu / từ trước dòng hiện tại), `PhraseIndexForWord`.
- **Giữ:** toàn bộ tokenize + map trên (Words, Slides, Phrases, Lines, các hàm
  `*IndexForWord`).
- **Viết thêm:** gom các map rải rác thành 1 `TokenIndexMap` thống nhất
  (từ ↔ cụm/câu ↔ dòng ↔ slide) để mọi tính năng (highlight, scroll tới từ,
  seek tới từ, nhảy) đều nói chuyện bằng chỉ số token — không cần tokenize lại.
  **ĐÃ LÀM (Windows, nhánh `feature/wordplayer-tokenize`, 29/11 — Manh bảo làm
  luôn, không đợi mac):** `TokenIndexMap` mới (`src/TransPeek.Core/FastRead/
  TokenIndexMap.cs`, + `RsvpEngine.BuildTokenMap`) gom Words/Slides/Phrases/
  Lines/Sentences + 4 hàm `*IndexForWord` + 4 hàm `*Range`; `BuildLines` nay
  dùng chung `BuildLineRanges` với map (1 quy tắc, 1 chỗ) — hành vi cũ không
  đổi; test hồi quy `TokenIndexMapTests` khớp map cũ 1-1. Chưa có code nào
  dùng map (WordPlayer mới nối vào sau, cùng nhánh).

**Trên trang (A) — TIẾP TỤC.** Đoạn trên trang hiện là 1 chuỗi text thô + 1 rect
(`TextParagraph`: Text + Rect; `BlockTextHoverService.TryGetParagraph` lấy qua
UIA `RangeFromPoint` + `ExpandToEnclosingUnit(Paragraph)` +
`GetBoundingRectangles`), chưa tokenize, chưa map từ → rect.
- **Giữ:** UIA probing (`TryGetParagraph`, `TryGetBlockText`), `TextParagraph`,
  `ContinuousListenChain` (so sánh đoạn bằng text đã chuẩn hoá).
- **Viết thêm:** tokenize đoạn thành từ (tái dùng kiểu tách whitespace của
  `RsvpEngine.SplitWords`) + map chỉ số từ → rect (qua UIA
  `GetBoundingRectangles` theo từng từ/dòng — app nào không cho rect từ thì
  rơi về rect đoạn, như mac). Không sửa đường probe đoạn hiện có.

### 7.5 (5) Cloud hay on-device đều được — TIẾP TỤC cả 2 nơi

Pattern giữ nguyên, chỉ đổi nguồn timestamp. Trên Windows **chưa có
abstraction TTS** (chỉ có `SystemSpeechService` WinRT trực tiếp — grep không
thấy interface `I*Speech`/`I*Tts` nào), nhưng **pattern provider đã có sẵn
2 lần** để làm theo: dịch có `ITranslationProvider` + `App.Providers`
(`GoogleTranslateProvider`, `OpenAiCompatibleProvider`), OCR có `IOcrProvider`.
- **Viết thêm:** 1 interface provider TTS (vd `ITtsProvider`) trả về audio +
  timepoints (tuỳ chọn) — WinRT là implementation on-device (không có
  timepoints → highlight theo cụm/câu, xem §3), Azure là implementation cloud
  (audio + timepoints → highlight theo từ). `WordPlayer` nhận provider qua
  dependency; chain (A) và reader (B) không đổi.
- **Giữ:** `SystemSpeechService` (WinRT, on-device, không key), `WordPlayer`
  (không biết provider nào đang chạy), chain + reader.
- **Lưu ý riêng Windows (đã kiểm chứng bằng code):** WinRT
  `SpeechSynthesizer` KHÔNG có word-boundary callback — `SystemSpeechService`
  chỉ có `SpeechEnded` (từ `MediaPlayer.MediaEnded`), biết khi nào hết 1 lượt
  đọc, không biết giọng đang ở từ nào. Nên on-device highlight theo cụm/câu
  (slide/dòng) là baseline; highlight theo từ bắt buộc dùng cloud (timepoints).
  Đúng như §3 đã chốt.
- Pro gate: TTS word-sync + cloud TTS nằm trong nhóm Pro nội bộ (xem §5) —
  đổi gate cần Manh chốt riêng, không tự khoá.

### 7.6 Quy tắc chi phí cloud (BYOK — áp dụng cả 2 bên, ghi theo yêu cầu Manh 2026-11-29)

- **Cloud TTS là Pro, BYOK** (bring-your-own-key): user nhập API key của họ.
  **Azure tự tính và tự thu tiền user trực tiếp — app KHÔNG cần tính
  token/phí** (app không bán API, không làm bảng giá, không ước lượng chi phí
  trong app).
- App chỉ cần: **chỗ nhập key** (lưu vào **Credential Locker** trên Windows —
  KHÔNG lưu plain text; lưu ý: `OpenAiCompatibleProvider` hiện vẫn lưu key plain
  text, đó là nợ đã ghi — key Azure phải vào Credential Locker ngay từ đầu),
  **gọi API**, và **báo lỗi rõ** khi key sai / hết quota / mất mạng.
- **Azure tính theo ký tự, không phải token như LLM.** Khi làm mục (2)
  prefetch: **chỉ tổng hợp trước 2–3 part sắp tới, đừng tổng hợp cả cuốn sách
  1 lúc** — user mới nghe 1 trang mà app đã tổng hợp hết thì phí tiền của họ.
  (Bên mac ghi cùng quy tắc này vào §7 của họ; key bên mac lưu Keychain.)

### 7.7 Đính chính — 2 tiền đề ban đầu (giống bên mac, kiểm chứng lại bằng code Windows)

- **(a) Lỗi "Full đọc ngắt từng từ" — KHÔNG CÓ trên Windows** (không phải
  "đã hết" mà là chưa từng có kiểu đó). Reader Windows đọc theo **cụm**
  ngay từ đầu (`BuildPhrases`, 1 utterance/cụm, cap 20 từ) — không có
  utterance/từ nên không có ngắt từng từ. Nhưng cũng cần nói rõ: Windows
  **chưa có "1 utterance liền mạch" cho cả bài** như Option B bên mac
  (1 utterance từ 21/11) — Windows là 1 utterance/cụm, giữa cụm có 1 lần
  tổng hợp mới. Đó là thiết kế hiện tại (pause tự nhiên ở cuối câu/mệnh đề),
  không phải bug — chỉ khi làm WordPlayer + cloud mới bàn tới 1 stream/part.
- **(b) Word-sync trong reader chỉ ở mức SLIDE/DÒNG, chưa tới mức từ.**
  Focus nhảy theo cụm → slide/dòng (`ShowSlide(SlideIndexForWord(...))` /
  `ShowLine(LineIndexForWord(...))`); highlight hiện tại chỉ có
  `HighlightCurrentLine` (tô dòng hiện tại, toggle, mặc định tắt) + ORP pivot
  (ký tự giữa, cam `#F6861F`). Highlight 6 lớp (§2) mới là spec + doc
  (`HIGHLIGHT_COLORS_UX_SPEC.md`), chưa có code vẽ trong reader. Muốn con trỏ
  từ chạy trong reader thì **view phải render thêm từ hiện tại** (giống mac)
  — đó là việc của bước vẽ, không phải của engine.

### 7.8 Thứ tự làm (đề xuất, theo hướng mac)

1. **(1) WordPlayer + (4) Tokenize/Map token trước** (nền móng) — bọc 2 driver
   hiện có dưới 1 interface + 1 con trỏ từ, gom map token thành `TokenIndexMap`.
2. **(5) Provider cloud khi tới Pro** — thêm `ITtsProvider` + Azure (BYOK,
   Credential Locker), WinRT giữ làm on-device.
3. **(2) Part + timepoints chỉ trong reader khi có cloud** — driver cloud
   dùng cụm làm part, prefetch 2–3 part. Trên trang không áp dụng với
   on-device (xem §7.3, §7.9).
4. Overlay highlight trên trang (bước 2) đi sau WordPlayer — vẽ rect từ qua UIA.
   **Nhánh (Manh 29/11 21:45):** tokenize/map + WordPlayer xong trên nhánh
   `feature/wordplayer-tokenize` rồi gộp về main trước; highlight (từ/câu/cụm/
   đoạn, trong reader + trên trang) làm trên 1 nhánh RIÊNG sau đó, không gộp
   chung vào nhánh wordplayer.

### 7.9 Đính chính (Manh 2026-11-29, từ chat TTS — đã ghi vào §7 mac, commit 4209b170 + ef8c7dd1; đã đối chiếu với code Windows)

**Đính chính 1 — "trên trang không có timer WPM" KHÔNG có nghĩa là trên trang
không chỉnh được tốc độ đọc.** Trên trang không có timer WPM kiểu RSVP (đồng hồ
đếm từ để nhảy slide), nhưng tốc độ giọng vẫn chỉnh được. Bên mac qua panel nhanh
trên indicator (1x/1.2x/1.5x/2x) và Settings → TTS; bên Windows áp nguyên tắc
tương tự với cơ chế native của mình: `App.Settings.SpeechRate` (Settings → TTS →
Default Speech Rate, 0.5–4.0) → `SystemSpeechService.SpeakAsync` đặt
`SpeakingRate` — `_iconSpeech` trên trang dùng chung service nên tốc độ đổi theo,
áp dụng từ utterance tiếp theo. Windows chưa có panel nhanh trên indicator (xem
§7.2) — đó là thiếu sót UI, không phải thiếu khả năng. Vì giọng là đồng hồ nên
đổi tốc độ giọng thì cả giọng lẫn highlight đều chạy nhanh/chậm theo. Điểm khác
thật giữa 2 nơi là **đồng hồ dẫn dắt** (giọng vs timer WPM), không phải có/không
có chỉnh tốc độ — nên 2 ngữ cảnh vẫn đánh giá riêng, không gộp làm 1.

**Đính chính 2 — mục (2) trên trang: "không bao giờ" sửa thành "KHÔNG ÁP DỤNG
với TTS on-device hiện tại".** Trên trang app vẫn lấy được block/câu/cụm/đoạn qua
UIA (chia part theo text thì làm được — đó là mục (4)); nhưng prefetch +
timepoints không có ý nghĩa với TTS on-device (tổng hợp tức thì, miễn phí, vị trí
từ đã có live — mac qua `willSpeakRange`, Windows highlight theo câu vì WinRT
không có callback từng từ; prefetch cần cầm cả tài liệu trước, còn text trên
trang chỉ khám phá dần từng block khi đọc). Timepoints chỉ có ý nghĩa khi nào
on-page dùng cloud (chưa có trong kế hoạch — Pro cloud chỉ trong reader); lúc đó
làm được dạng giới hạn (block hiện tại + block tiếp theo làm part), quyết riêng
sau. (Đã sửa §7.1 + §7.3 theo đính chính này.)

**Kèm theo: trên trang KHÔNG cần driver visual riêng** — driver visual chỉ để
đọc im lặng bằng timer WPM trong reader; trên trang giọng là đồng hồ duy nhất,
chỉnh tốc độ nằm trong chính driver TTS. (Đã đối chiếu: `_timer` chỉ có trong
`RsvpReaderViewModel`, không có timer nào trên trang — xem §7.2.)

### 7.10 Bốn lớp bảo vệ khi làm theo hướng SwiftRead (Manh 2026-11-29, từ chat mac)

Hướng vẫn đúng, rủi ro THẤP chứ không phải không có — thấp là nhờ cách làm,
không phải nhờ may mắn. Nói thẳng trước: câu "code cũ giữ nguyên, chỉ thêm lớp
interface + map lên trên" là MỤC TIÊU thiết kế, không phải đảm bảo tự động.
Có vài hàm hiện tại SẼ phải chạm vào, và đó đúng là chỗ dễ gãy. 4 lớp dưới đây
áp dụng cả 2 bên; bên Windows làm theo khi tới lượt (mac đi trước, nhánh
`feature/wordplayer-tokenize` sau reset tuần thứ Hai 2026-11-30 02:58; Windows
tạo nhánh cùng tên sau khi mac ổn).

1. **Nhánh riêng, main không đụng** — main giữ nguyên, xanh như hiện tại.
   Không merge gì cho tới khi CI xanh trên nhánh + Manh test bản nhánh.
2. **Thêm mới trước, đổi cũ sau, từng bước nhỏ** — xây `TokenIndexMap` +
   `WordPlayer` thành code mới nằm cạnh đường cũ trước, rồi mới chuyển từng
   đường cũ sang dùng nó, mỗi bước 1 commit riêng, kiểm tra từng bước.
   Không viết lại 1 lần lớn.
3. **Test + đối chiếu hành vi** — test hiện có phải xanh; thêm test hồi quy
   cho map token (chỉ số token ↔ vị trí phải khớp 1-1, slide suy ra phải
   giống slide hiện tại). Chỗ nào lệch là biết ngay.
4. **Manh test bản nhánh trước khi merge** — có danh sách kiểm tra các tính
   năng đang ngon (luật loa, 6 lớp highlight, scroll-hide, đọc từ vùng chọn,
   reminder, panel, icon float...) để rà soát từng cái trên bản nhánh, cái
   nào hỏng là thấy ngay, không merge.

**Điểm chạm Windows (đối chiếu code thật, main `7ba38158`):**

| Chỗ mac phải chạm | Tương đương Windows | Rủi ro nếu làm sai |
|---|---|---|
| `startPlayback()` — đổi if/else chọn clock sang đổi driver trên cùng con trỏ | `RsvpReaderViewModel.RestartPacing()` (`src/TransPeek/FastRead/RsvpReaderViewModel.cs:447`): `if (UsePhraseSpeech)` (450) chọn `SpeakCurrentPhraseAsync()` (456, giọng) hoặc `_timer` (460-461, WPM); `UsePhraseSpeech` (469) = loa bật + có speaker + `ProGate.WordSyncEnabled`; giọng xong thì `OnSpeechEnded` (563) → `AdvanceAfterSpeechEnded` (577) | Đổi driver mà con trỏ từ không chung thì giọng với timer lệch nhau; đường timer phải giữ nguyên cho đọc im lặng |
| `RSVPEngine.tokenize` — slide + dòng Style 2 suy từ cùng 1 danh sách token | `RsvpEngine.Build()` (`src/TransPeek.Core/FastRead/RsvpEngine.cs:24`): `RsvpDocument.Words` + `Slides` (`RsvpSlide.StartWordIndex`) + `BuildLines` (157, ≤ 12 từ/dòng) + `BuildPhrases` (179, cap 20 từ); map `SlideIndexForWord` / `LineIndexForWord` / `PhraseIndexForWord` | `TokenIndexMap` mới mà suy slide/dòng khác cách tính hiện tại thì cách đọc lệch (sai slide, sai dòng Style 2) |
| `handleWordRange` trên trang — đổi tra theo NSRange sang tra theo chỉ số token | **Windows CHƯA CÓ hàm này** — trên trang hiện chỉ ở mức đoạn văn, chưa có tra theo từ: `BlockTextHoverService.TryGetParagraph` (321: `RangeFromPoint` → `ExpandToEnclosingUnit(Paragraph)` → `GetBoundingRectangles`) + `TryGetBlockText` (277); `ContinuousListenController.TryGetParagraphAt` (164); `TextParagraph` (Text + Rect); `ContinuousListenChain` | Việc mới là CỘNG THÊM (tokenize đoạn bằng `RsvpEngine.SplitWords` + map chỉ số từ → rect qua UIA `GetBoundingRectangles` từng từ/dòng, app nào không cho rect từ thì rơi về rect đoạn). Đường probe đoạn hiện có KHÔNG được sửa — map mới mà lệch với probe thì highlight sai từ |
| resume — đổi từ "đọc lại từ đầu slide" sang "đọc tiếp từ đúng từ đã dừng" | `RsvpReaderViewModel.SetPlaying(bool)` (396): đang tạm dừng thì `RestartPacing()` từ vị trí đang giữ (mức cụm/slide-dòng); đọc xong rồi thì đọc mới từ slide 0 / dòng 0. SwiftRead đổi thành đọc tiếp từ đúng từ đã dừng (`CurrentWordIndex`, xem §7.4) — đổi hành vi có chủ ý; `Restart()` (731) vẫn là "đọc lại từ đầu" | Resume sai điểm thì đọc lại từ đầu cụm/slide thay vì đúng từ — phải test rõ: tạm dừng giữa cụm rồi resume, đọc xong rồi bấm phát lại |

### 7.11 Auto-switch language — tự chuyển giọng theo ngôn ngữ trong context (Manh 2026-11-29, thêm vào plan 20:22 + 20:24)

Context chứa 2 ngôn ngữ thì giọng tự chuyển theo từng đoạn. **KHÔNG hardcode
cặp EN–VI** — user chọn tập ngôn ngữ mình nghe trong Settings, mặc định English
+ ngôn ngữ hệ thống (máy Manh: EN + VI; máy user Pháp: EN + FR; đổi được).
Mặc định 1 ngôn ngữ là English (fallback khi nhận diện không chắc) — English là
ngôn ngữ gốc của app + phổ biến nhất; mặc định chứ không ghi cứng. Nằm trong
TTS driver chung nên chạy cả trên trang lẫn trong reader — là engine cho
control "autoswitch voice" đã nêu trong `SPEECH_PLAYER.md` §1. **Làm sau
bước 3** (WordPlayer + highlight từng từ + resume, vì cần `TokenIndexMap` +
TTS driver thống nhất trước). Đã ghi vào §7 repo mac (commit `29dbc461` +
`45eb8865`, docs-only).

**Lớp 1 — dùng source/target đã set (ưu tiên trước, không cần nhận diện):
Windows ĐÃ CÓ ở panel.** Speak text gốc thì giọng source language, speak bản
dịch thì giọng target language — user đã set sẵn trong panel:
- Panel: loa input → `SpeakAsync(_sourceText, _detectedSourceLanguage ??
  App.Settings.SourceLanguage)`; loa output → `SpeakAsync(_translationText,
  App.Settings.TargetLanguage)` (`TranslatePanelWindow.xaml.cs:320, 658, 662,
  778, 781`). `_detectedSourceLanguage` là ngôn ngữ provider dịch tự nhận
  diện lúc dịch (khi source = Auto).
- Reader chỉ đọc text gốc nên luôn đọc bằng giọng ngôn ngữ gốc (xem dưới);
  trên trang click-to-listen cũng nói text đã chọn bằng ngôn ngữ nguồn
  (`App.xaml.cs:867`: source = Auto thì nhận diện, không thì dùng source đã set).

**Lớp 2 — nhận diện theo đoạn (chỉ khi ngôn ngữ chưa biết, hoặc 1 text chứa 2
ngôn ngữ bên trong): Windows CHƯA CÓ đủ.** Đối chiếu code thật (main `ca2e6a9e`):

- **Có sẵn 1 heuristic vi/en, toàn-text — không phải recognizer chung:**
  `SystemSpeechService.DetectLanguage(text)` (`Services/SystemSpeechService.cs:79`)
  chỉ quét dấu tiếng Việt (ăâêôơưđ + nguyên âm có dấu) → có dấu thì `"vi"`,
  không thì `"en"`. Dùng ở 3 chỗ, đều toàn-text: reader lúc nạp text
  (`RsvpReaderViewModel:366`, `_speakLanguageCode` mặc định `"en"`, mọi cụm
  sau đó đọc cùng 1 giọng này — `SpeakCurrentPhraseAsync:544`); click-to-listen
  trên trang (`App.xaml.cs:867`); cả chuỗi chain giữ 1 ngôn ngữ
  (`ContinuousListenController.StartChain(paragraph, language, ...)`).
  Text lẫn 2 ngôn ngữ hôm nay đọc bằng 1 giọng duy nhất — đó đúng là chỗ
  Lớp 2 phải sửa.
- **Thiếu 4 thứ:** (1) recognizer chung cho mọi ngôn ngữ trong tập user chọn
  (DetectLanguage chỉ biết vi/en — tiếng Pháp, Trung, Hàn... không nhận diện
  được); (2) tách text thành từng đoạn theo ngôn ngữ (cần token map từ bước
  WordPlayer); (3) tập ngôn ngữ nghe trong Settings (chưa có setting này —
  chỉ có `SourceLanguage`/`TargetLanguage`; mặc định English + ngôn ngữ hệ
  thống chưa làm); (4) quy tắc đoạn quá ngắn thì không chuyển giọng (giữ
  nguyên tắc chung như mac).
- **Ràng buộc 1 utterance = 1 giọng (giống mac):** `SpeakAsync(text,
  languageCode)` (`SystemSpeechService.cs:95`) đặt voice rõ ràng theo từng
  lần gọi (`PickVoice(languageCode)`, 115 — không đặt thì giọng lần trước
  dính sang ngôn ngữ sau). Muốn chuyển giọng giữa chừng thì chia thành từng
  utterance theo đoạn, nối tiếp như chuỗi cụm hiện tại — không nhét 2 giọng
  vào 1 lần gọi.
- **Cơ chế nhận diện của Windows chưa kiểm chứng — cần spike riêng, không
  đoán tên API.** Khi tới bước này: tra tài liệu chính chủ (Microsoft Learn)
  xem Windows có API nhận diện ngôn ngữ nào dùng được (on-device, không gọi
  mạng), đối chiếu với heuristic hiện có — chỉ dùng khi đã xác minh, không
  lấy tên từ trí nhớ hay trang thứ ba.

**Bài học từ mac (Manh 2026-12-02, chỉ thị: khi Windows làm auto-switch thì
nối CẢ đường icon click speak, không chỉ reader):** bên mac auto-switch đã
chạy ngon trong reader (Full + Lite) vì reader dùng TTSDriver có segmenter,
nhưng icon float vẫn KHÔNG đổi giọng — đường trên trang chạy code khác hẳn
(ContinuousSpeakController → SpeechPlayer → speakContinuous, 1 utterance,
1 giọng, nhận diện cả khối text), segmenter chưa bao giờ chạy ở đó. Manh đã
duyệt khung nối riêng: sửa trong `SpeechPlayer.startTask()` — chia text thành
đoạn theo ngôn ngữ rồi nói qua `speakContinuousSegments` (đang làm trên
nhánh `feature/auto-switch-highlight`). **Windows phải nối luôn cả 2 đường
ngay từ đầu:** (1) reader — qua WordPlayer / SystemSpeechPlayerAdapter (nói
theo cụm, chia utterance theo đoạn ngôn ngữ); (2) icon click speak trên trang
— `App.StartClickToListenAsync` → `SystemSpeechService.SpeakAsync` + chain
`ContinuousListenController` (hôm nay cả chuỗi chain giữ 1 ngôn ngữ,
`StartChain(paragraph, language, ...)`; nói theo đoạn trong chain cũng phải
chia utterance theo đoạn ngôn ngữ). Đừng để reader đổi giọng mà icon không
đổi — đúng cái hố mac vừa rơi vào.

**Nguyên tắc chung (Manh 2026-11-29 21:03, đã ghi §7 mac, commit `38b61b7c`):
TTS speak theo ngôn ngữ trong context, switch giọng cho đúng.** Giọng đi theo
text đang đọc, không đi theo 1 ngôn ngữ cố định:
- Context trộn EN + VI trong câu → nhận diện từng đoạn + auto-switch.
- Context chỉ EN → speak đúng giọng EN (không cần switch).
- Context chỉ VI → speak đúng giọng VI (không cần switch).

**Trường hợp cụ thể (context EN+VI, target VI)** — bảng mac, nguyên tắc chung
giữ nguyên cho Windows; cột cuối ghi rõ ô nào Windows đã có hôm nay:

| # | Source | System | Tập TTS mặc định | Đọc text gốc (trộn EN+VI) | Đọc bản dịch | Windows hôm nay |
|---|---|---|---|---|---|---|
| 1 | Auto (thường dùng nhất) | EN | {EN, VI} | Nhận diện từng đoạn, giới hạn {EN, VI} | Giọng VI theo target | Bản dịch giọng VI: ĐÃ CÓ (panel đọc bản dịch bằng `TargetLanguage`). Nhận diện từng đoạn: CHƯA (Lớp 2) |
| 2 | English (chọn thẳng) | EN | {EN, VI} | Bắt đầu giọng EN + gợi ý EN; đoạn nào chắc là VI thì chuyển VI, hết đoạn VI thì về EN | Giọng VI | "Gợi ý EN" = lấy source làm gợi ý nhận diện — CHƯA CÓ cơ chế gợi ý |
| 3 | Auto | VI | {EN, VI} | Như case 1 | Giọng VI | Như case 1 |
| 4 | English | VI | {EN, VI} | Như case 2 | Giọng VI | Như case 2 |

Tập TTS = {English (fallback)} ∪ {ngôn ngữ hệ thống} ∪ {source nếu chọn thẳng}
∪ {target}, bỏ trùng — không ghi cứng cặp nào. System EN hay VI đều ra
{EN, VI} trong ví dụ này vì VI đã có trong target. Nhận diện chỉ chạy khi cần
(source Auto hoặc text trộn 2 ngôn ngữ); đoạn quá ngắn hoặc nhận diện không
chắc thì không chuyển giọng, giữ giọng hiện tại. (Windows hôm nay chạy
`DetectLanguage` toàn-text mỗi lần nạp text/bấm nghe — việc "chỉ chạy khi cần"
là 1 phần của Lớp 2, chưa làm.)

## Liên kết

- Spec mac: repo `TranManhTuanLabs/TransPeek`,
  `docs/FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` (commit `ec7c452c`,
  https://github.com/TranManhTuanLabs/TransPeek/commit/ec7c452cd43d9fb74a0c180f86ce12f9a7dbac80)
  — mirror spec này.
- Research dùng chung (repo mac, không copy sang Windows):
  `docs/RESEARCH/tts-speechify-naturalreader/recommendation.md` (§3 TTS,
  §8 thứ tự triển khai, §9 rủi ro) và `rsvp-report.md` §6.5 (dấu phẩy),
  §6.1–§6.4 (khả thi tích hợp native).
- Windows: [Speech Player](SPEECH_PLAYER.md) (luật loa + indicator + 1
  giọng) · [Speech Engine](SPEECH_ENGINE.md) (WinRT, không SAPI Desktop)
  · [Fast Read](FAST_READ.md) (RSVP, `RsvpReaderViewModel`,
  `BuildPhrases`) · [Float Icon](FLOAT_ICON.md) ·
  [Highlight Colors UX](../UI/UX_DESIGN/HIGHLIGHT_COLORS_UX_SPEC.md)
  (6 lớp màu + hiện/ẩn + "Line follows" + ẩn lúc cuộn).
