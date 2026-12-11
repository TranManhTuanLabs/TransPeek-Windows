# Highlight Colors — màu + hiện/ẩn 6 lớp (bản nháp)

> Trạng thái: **bản nháp — SPEC, chưa làm code.** Windows chưa có mục
> "Highlight colors" trong Settings và chưa có overlay highlight trên
> trang (bước 2). Doc này định nghĩa màu + luật hiển thị cho cả mặt đọc
> (Full / Lite / Nghỉ — xem `FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md`) lẫn
> overlay trên trang khi bước 2 làm. Hướng triển khai + giới hạn cho 2
> use case (mặt đọc / app khác) đã chốt ở §8 sau spike 30/11.
>
> Mirror spec mac `docs/UI/UX_DESIGN/HIGHLIGHT_COLORS_UX_SPEC.md`
> (repo `TranManhTuanLabs/TransPeek`, main). Màu đã chốt 2026-11-27
> theo Speechify + pastel bản thử bên mac. Windows dịch sang ngữ cảnh
> WinUI (xem §6): Settings → **TTS Speech** (Windows không có tab
> "Audio" như mac), `ColorPicker` native WinUI, khung qua UIA
> `TextPattern.GetBoundingRectangles()` thay cho `AXBoundsForRange`.

## 1. Bố cục — 6 hàng + preset + Reset all

Mục "Highlight colors" trong Settings → TTS Speech. 6 hàng, thứ tự
đã chốt:

**Underline → Vertical line → Word → Sentence → Paragraph → Block.**

Mỗi hàng, từ trái sang phải:

- **Tên + 1 dòng mô tả** — tên lớp ("Underline", "Vertical line",
  "Word", "Sentence", "Paragraph", "Block") + 1 dòng nói lớp đó đánh
  dấu cái gì.
- **Nút info ("i")** — nút nhỏ sau chữ của hàng. Bấm mở popover giải
  thích lớp đó hoạt động ra sao + phát hiện bằng cách nào, 2–3 câu
  tiếng Anh (giữ nguyên wording như mac — xem §2). Popover của
  Vertical line và Paragraph có thêm mục "How it works"; 4 lớp còn lại
  chỉ có phần giải thích.
- **Hex** — màu hiện tại dạng `#RRGGBB` (monospace). Chỉ hiển thị, không
  phải ô nhập. Đặt sát nhóm Show/Hide + Toggle ([hex] [Show/Hide]
  [Toggle]) để 3 cái đọc như 1 control, tách khỏi colour well.
- **Toggle Show/Hide** — `Toggle` native WinUI cạnh colour well. Nhãn
  theo trạng thái: "Show" khi lớp đang bật, "Hide" khi đang tắt — luôn
  nói lớp đang hiện hay đang ẩn. Màu vẫn chỉnh được khi lớp đang ẩn,
  để user chỉnh trước rồi bật sau.
- **Colour well** — `ColorPicker` native WinUI (không chỉnh opacity).
  Bấm mở panel màu hệ thống (wheel, slider, palette, eyedropper).
- **Reset** — trả riêng lớp đó về màu mặc định.

Dưới mỗi hàng: **6 preset swatch** (hình tròn): bấm 1 cái là đổi màu
lớp đó ngay. Màu hiện tại có vòng đậm để thấy preset nào (nếu có) đang
dùng. The presets hold the 6 layer colors (per mac). Hex can also be
typed or pasted in the color picker flyout (the picker's hex field,
not the row's hex label) — Manh 2026-12-11.

Chỉ dưới hàng Vertical line: picker **"Line follows"** (xem §4):
Sentence / Paragraph / Block.

Cuối mục: **"Reset all to default"** — trả màu + Toggle Show/Hide của
cả 6 lớp + picker "Line follows" về mặc định chính (không động tới
toggle "Hide highlights while scrolling" bên dưới — đó là tuỳ chọn
hành vi, không phải mặc định của lớp).

## 2. 6 lớp + màu mặc định (đã chốt 2026-11-27)

| Lớp | Đánh dấu cái gì | Mặc định | Opacity | Bật mặc định |
|---|---|---|---|---|
| Underline | Vạch 2.5 pt đặc dưới từ + câu đang đọc | `#5666F0` (chàm, cùng màu từ) | 1.0 (đặc) | Bật |
| Vertical line | Vạch 1.75 pt đặc ở mép trái block (trong dải 8 pt bên cạnh chữ); dài theo đơn vị chọn ở §4 | `#8CBFFF` (xanh dương nhạt) | 1.0 (đặc) | Tắt |
| Word | Tô nền từ đang nói | `#5666F0` (chàm Speechify) | 0.30 | Bật |
| Sentence | Tô nền câu đang đọc | `#ABB3FE` (tím nhạt Speechify) | 0.30 | Tắt |
| Paragraph (cụm) | Tô nền đoạn quanh câu đang đọc — nhóm câu không có ranh giới đoạn giữa chúng (dòng trống, 1 lần xuống dòng, hoặc câu sau thụt đầu dòng). Block không có ranh giới thì cụm duy nhất là cả block và vẫn tô (hướng A — Manh chốt 2026-12-12, giống mac; trùng màu với Block thì user tự tắt 1 lớp) | `#FFC2D1` (hồng nhạt) | 0.30 | Tắt |
| Block | Tô nền cả block đang đọc | `#BFF2B3` (xanh lá nhạt) | 0.30 | Tắt |

**Mặc định chỉ bật từ + gạch chân** — Manh muốn lần đầu hiện ít nhất,
user tự bật thêm. Màu mặc định là hex `#RRGGBB`. Block, paragraph và
line giữ bảng pastel từ bản thử (Manh 2026-11-24 00:38): hex là giá trị
làm tròn của RGB overlay dùng trước đó, nên nhìn giống hệt màu cũ.
Paragraph mặc định hồng nhạt — 1 preset đã có trong bảng, khác 4 fill
còn lại. Từ và câu theo Speechify (Manh 2026-11-27 03:41 — đọc từ source
extension Speechify: theme mặc định, trang sáng): từ là highlight50
chàm `#5666F0`, câu là highlight30 tím nhạt `#ABB3FE`. Câu của
Speechify gốc là `#e0e3ff` (highlight20) nhưng ở fill 0.30 thì nhạt tới
mức gần như không thấy, nên câu dùng bậc đậm hơn 1 nấc. Speechify tô
đặc (1.0) đồng thời tô lại màu chữ; overlay này tô đè lên trang nên
không tô lại màu chữ được — fill giữ mờ 0.30 để chữ bên dưới vẫn đọc
được. Chỉ lấy hue của Speechify, không lấy opacity. Gạch chân mặc định
là chàm của từ `#5666F0` — gạch chân đánh dấu từ + câu nên cùng màu từ.
Thứ tự vẽ (dưới lên trên): block, paragraph, sentence, word, rồi vạch,
rồi gạch chân — fill mờ nên các lớp chồng lên nhau hoà vào nhau thay vì
che nhau; vạch và gạch chân đặc nên đọc rõ trên cùng.

**Popover giải thích (giữ nguyên wording tiếng Anh như mac):**

- Underline: "A thin line under the word and sentence being read, in
  the underline color. It shows even when the fills are off, so you
  can use it instead of the fills. No rectangle, so no hard edge."
- Vertical line: "A thin vertical bar left of the block, as tall as
  the unit it follows (see 'Line follows': sentence / paragraph /
  block). It helps the eye find the unit being read at a glance."
  Thêm mục "How it works": picker "Line follows" (Sentence / Paragraph
  / Block, mặc định Sentence); fallback đơn vị chọn → câu → cụm, không
  bao giờ về block; không có frame nào thì không vẽ vạch; vạch vẫn theo
  đơn vị dù fill của đơn vị đó đang ẩn (xem §4).
- Word: "Highlights the word being spoken. It needs the app to
  provide the word's position (`TextPattern.GetBoundingRectangles` —
  mac: `AXBoundsForRange`); if the app does not provide it, the word
  highlight is skipped."
- Sentence: "Highlights the sentence containing the word being
  spoken. It needs the app to provide the sentence's position; if
  the app does not provide it, the sentence highlight is skipped."
- Paragraph: "Highlights the paragraph containing the current
  sentence. A paragraph is detected by a blank line, a single line
  break, or an indented line. If the block has no paragraph break,
  the whole block is one paragraph and is highlighted as a whole."
  Thêm mục "How it works": cụm là đoạn chứa câu đang đọc (dòng trống,
  1 lần xuống dòng, hoặc dòng thụt đầu dòng — thụt đầu dòng nghĩa là
  tab hoặc 2+ khoảng trắng ở đầu câu sau; 1 khoảng trắng không tính);
  block không có ranh giới đoạn thì là 1 cụm duy nhất, tô cả block;
  Paragraph và Block chồng màu quá thì tắt 1 lớp (xem §3).
- Block: "Highlights the whole text block being read. It is always
  available when a block is detected."

## 3. Hành vi

- **Đổi là có hiệu lực ngay — không restart.** Overlay đọc màu từ
  settings lúc vẽ, và timer follow vẽ lại mỗi 0.3 s trong lúc hiện, nên
  màu chọn trong Settings hiện ở lần vẽ sau (ngay nếu indicator đang
  hiện, không thì ở lần nghe sau).
- **Lưu dạng chuỗi hex** trong `settings.json` — key ĐỀ XUẤT (chưa có
  trong code; `AppSettings.cs` hiện chỉ có `RsvpHighlightCurrentLine`
  cho highlight dòng ở Style 2): `HighlightUnderlineHex`,
  `HighlightLineHex`, `HighlightWordHex`, `HighlightSentenceHex`,
  `HighlightParagraphHex`, `HighlightBlockHex` (màu) +
  `HighlightUnderlineShown`, `HighlightLineShown`, `HighlightWordShown`,
  `HighlightSentenceShown`, `HighlightParagraphShown`,
  `HighlightBlockShown` (bật/tắt) + `HighlightLineFollows`
  ("Sentence"/"Paragraph"/"Block") + `HighlightHideWhileScrolling`
  (bool). Giá trị lưu sai (chỉ có thể do sửa tay file settings) thì rơi
  về màu mặc định của lớp đó.
- **Opacity cố định, không chỉnh được.** Fill luôn 0.30, vạch luôn đặc
  (1.0) — picker không có chỉnh opacity, không lưu opacity. Fill đặc
  hoàn toàn sẽ che chữ, vạch phải đọc như dấu mốc chứ không phải vết mờ.
- **Hex field lives in the picker.** The hex text next to the well
  only shows the current value; change the color with the well
  (system color panel), a preset swatch, or the hex field inside the
  color picker (type or paste #RRGGBB) — Manh 2026-12-11. No guard
  against a bad pick: Reset or a preset swatch is the way back — no
  block or extra confirmation when typing hex.
- **Cụm (paragraph) là nhóm câu quanh câu đang đọc, tách theo ranh giới
  đoạn.** Controller tách text của block thành đoạn tại: dòng trống (2+
  lần xuống dòng giữa các câu), 1 lần xuống dòng (1), hoặc câu sau thụt
  đầu dòng (tab hoặc 2+ khoảng trắng ở đầu câu; 1 khoảng trắng không
  tính). CRLF tính là 1 lần xuống dòng. Quy tắc này đã kiểm chứng bằng
  mô phỏng 9 trường hợp bên mac (xem spec mac §4).
- **Cụm luôn tô, kể cả khi block chỉ có 1 cụm** (hướng A — Manh chốt
  2026-12-12, giống mac). Block không có ranh giới đoạn thì cụm duy
  nhất chính là cả block và vẫn vẽ fill cụm; nếu chồng màu với fill
  Block thì user tự tắt 1 trong 2 lớp. (Trước đây spec ghi không vẽ
  fill cụm khi 1 cụm — Manh test bản #377 thấy bật Paragraph không
  hiện gì nên đổi.)
- **Pause giữ highlight ở từ dừng; hết unit thì gỡ highlight; tắt loa
  (speaker OFF) thì không highlight** — xem
  `../../FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` §2.

## 4. "Line follows" — vạch theo đơn vị nào

Picker dưới hàng Vertical line: **Sentence / Paragraph / Block**,
mặc định **Sentence**. Vạch dài bằng đơn vị đang theo.

- **Fallback:** đơn vị chọn → câu → cụm, **không bao giờ về block**.
  Vd: chọn Paragraph mà cụm không có frame thì về câu; câu cũng không
  có frame thì không vẽ vạch.
- **Không có frame nào thì không vẽ vạch** — không đoán, không vẽ vạch
  dài bằng cả block.
- **Vạch vẫn theo đơn vị dù fill của đơn vị đó đang ẩn** — tắt fill câu
  không làm vạch ngừng theo câu.

## 5. Ẩn lúc cuộn — "Hide highlights while scrolling"

Toggle riêng dưới mục màu, **mặc định BẬT**. Khi khung block đổi
(trang đang cuộn) thì ẩn fill + vạch; khi khung đứng yên 2 lần poll
(~0.6 s) thì hiện lại. Hành vi này đã làm bên mac (27/11); trên Windows
là spec cho overlay bước 2 + mặt đọc — chưa làm.

## 6. Giới hạn kỹ thuật

- **Fill hình chữ nhật có cạnh cứng.** Overlay tô hình chữ nhật trên
  trang, không tô theo hình từng glyph như Speechify (Speechify tô
  chính chữ nên không có cạnh cứng). Cạnh cứng rõ hơn ở chỗ các lớp
  chồng nhau.
- **Không đổi được màu chữ.** Speechify tô lại màu chữ của chính nó;
  overlay WinUI tô đè lên trang của app khác nên không đổi màu chữ
  được — vì vậy fill giữ mờ 0.30.
- **Chỉ vẽ khi app cho khung.** Khung từ/câu/cụm lấy qua UIA
  `TextPattern.GetBoundingRectangles()` (mac: `AXBoundsForRange`). App
  nào không cho khung từ thì bỏ qua highlight từ; không cho khung câu
  thì bỏ qua highlight câu — không bịa khung, không ước lượng vị trí.
- **Vạch 1.75 pt trong dải 8 pt** bên trái block; vạch không đè lên chữ.
- **Màu highlight cố định, không đổi theo dark/light.** Icon float theo
  dark/light system cũng chưa làm (xem `FEATURES/FLOAT_ICON.md`) — 2
  việc khác nhau, không gộp.
- **WinRT không có word-boundary callback** nên highlight theo từ
  không chạy từng từ một trên TTS on-device: từ được tô là từ con trỏ
  WordPlayer đang chỉ (từ đầu của unit hiện tại). Chạy từng từ thật
  cần cloud TTS speech marks (sau này). Cơ chế vẽ đã chốt sau spike
  30/11 — xem §8 (mặt đọc: `TextHighlighter` native; trên trang:
  overlay + UIA).

## 7. Chưa làm / làm sau

- **Overlay highlight trên trang (bước 2: đọc nối tiếp + chaining)** —
  chưa làm trên Windows. Hướng triển khai + giới hạn đã chốt ở §8:
  overlay trong suốt + UIA `GetBoundingRectangles()`; word là thử
  nghiệm (phụ thuộc app có cho khung từ không), câu/cụm/block làm
  bình thường. Khi làm: chaining qua `SpeechEnded` (hết 1 block →
  hit-test UIA 1 điểm ngay dưới khung block vừa đọc để tìm block tiếp
  theo, như Model A bên mac). Kế hoạch thử bên mac là research dùng
  chung trong repo mac
  (`docs/RESEARCH/tts-speechify-naturalreader/step2-trial-plan.md`),
  không copy sang Windows.
- **Mục "Highlight colors" trong Settings** — chưa có UI; làm cùng đợt
  với overlay / word-sync, sau nhánh `feature/shared-read-focus`
  (xem `../../FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` §6).

## 8. Hướng triển khai — 2 use case (Windows, spike 30/11)

Có 2 trường hợp highlight, cơ chế khác nhau hoàn toàn.

### 8.1. Mặt đọc — Full / Lite / Nghỉ (trong app mình)

- **Cơ chế: `TextHighlighter` native** (`Microsoft.UI.Xaml.Documents.TextHighlighter`,
  Windows App SDK 1.8, đã xác minh trên Microsoft Learn 30/11): gắn vào
  `TextBlock.TextHighlighters`, 1 range `TextRange{StartIndex, Length}`
  cho unit đang đọc. Không đo rect, không Border overlay, không đổi
  control. Nó tự xử lý wrap và tự đi theo `TranslateTransform` (cái dịch
  pivot của Style 1); đổi từ chỉ cần thay 1 range.
- **4 lớp fill (Word / Sentence / Paragraph / Block):** mỗi lớp 1
  `TextHighlighter`, thứ tự vẽ = thứ tự trong `TextHighlighters` (dưới
  lên trên: block, paragraph, sentence, word — theo §2).
- **Underline:** không dùng `TextHighlighter` (nó chỉ tô nền) — gạch
  chân 2.5 pt vẽ riêng dưới chữ.
- **Vertical line:** thanh Border riêng ở mép trái block (dải 8 pt),
  dài theo đơn vị "Line follows" (§4).
- **Nguồn vị trí:** `WordPlayer.CurrentWordIndex` + `TokenIndexMap`
  (`SentenceRange` / `PhraseRange` / `LineRange`) → đổi sang offset ký
  tự bằng công thức cộng dồn (độ dài từ + 1), mẫu đã có trong
  `RsvpEngine` (tính pivot). Offset tính bằng UTF-16; tiếng Việt trong
  BMP nên `string.Length` C# khớp.
- **Giới hạn:**
  - Từ được tô là từ con trỏ đang chỉ (từ đầu của unit hiện tại), KHÔNG
    chạy từng từ một — TTS on-device không báo ranh giới từ. Chạy từng
    từ thật cần cloud TTS speech marks (sau này).
  - `TextHighlighter` không có padding/bo góc — fill ôm sát glyph theo
    từng dòng. Lớp Line Style 2 giữ nguyên Border (Padding 6,2 +
    CornerRadius 4) như hiện tại.
  - `TextHighlighter` không trả rect — không dùng để cuộn tới từ (Style 2
    vẫn cuộn theo dòng bằng `Border.StartBringIntoView`).
  - Đổi từ = thay 1 range → vẽ lại text (không tránh được với mọi cách
    highlight).

- **Đã làm — lớp Word (01/12, nhánh `feature/highlight-word`):** 1
  `TextHighlighter` cho mỗi mặt đọc, màu Word `#5666F0` alpha 0.30
  (`0x4D`), `Foreground` null (không đổi màu chữ). Code dùng chung ở
  `src/TransPeek/FastRead/WordHighlight.cs` (`Create` / `Range` /
  `Apply`); view model expose `CurrentWordIndex` (từ con trỏ đang chỉ)
  và `CurrentWordIndexInLine` (từ trong dòng, Style 2). Full Style 1:
  `FastReadWindow.RenderSlide`; Full Style 2: 1 highlighter/dòng trong
  `Style2ReadingView` (range chỉ ở dòng hiện tại); Nghỉ + Lite dùng
  chung `CompactReadingView.RenderSlide`. **Luôn bật ở đợt này** (theo
  mặc định Word BẬT ở §3); nút Show/Hide từng lớp làm cùng mục
  "Highlight colors" trong Settings (§7). Từ được tô là từ đầu của unit
  hiện tại — theo giới hạn trên, chưa chạy từng từ một.

### 8.2. Trên trang — app khác (Word / Chrome / ...)

- **Cơ chế: KHÔNG có native — phải tự vẽ.** Windows không cho tô chữ
  trong cửa sổ của app khác. Cách làm: 1 cửa sổ overlay trong suốt, nằm
  trên cùng (topmost), xuyên chuột (click-through), vẽ hình chữ nhật tại
  khung lấy qua UIA `TextPattern.GetBoundingRectangles()`. Mac làm y vậy
  (AXBoundsForRange + overlay).
- **6 lớp đều vẽ trên overlay:** 4 fill = hình chữ nhật; underline = đường
  dưới từ/câu; vertical line = thanh ở mép trái block.
- **Nguồn vị trí:** UIA TextPattern trên element đang đọc; range
  từ/câu/cụm/block → `GetBoundingRectangles()`.
- **Word là thử nghiệm:** phụ thuộc app có cho khung từng từ không
  (Word/Chrome thường cho; app khác chưa chắc). Không có khung từ → bỏ
  qua highlight từ, không bịa khung, không ước lượng vị trí. Câu/cụm/block
  lấy khung theo range nên làm bình thường.
- **Giới hạn:**
  - App không hỗ trợ TextPattern → không highlight được gì.
  - Không có khung từ/câu → rơi về tô cả block (khung block lấy từ
    bounding rect của element).
  - Fill hình chữ nhật có cạnh cứng (không tô theo glyph như Speechify);
    không đổi được màu chữ nên fill giữ mờ 0.30.
  - Overlay phải bám theo cuộn/trang đổi — ẩn lúc cuộn (mặc định bật, §5)
    rồi hiện lại khi khung đứng yên.
  - Màu highlight cố định, không đổi theo dark/light.

## Liên kết

- [TTS word-sync highlight](../../FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md)
  (spec highlight từ/câu theo giọng — 1 component chung Full + Lite +
  Nghỉ; màu + luật hiển thị ở doc này)
- [Speech Player](../../FEATURES/SPEECH_PLAYER.md) (luật loa + indicator
  + 1 giọng tại 1 thời điểm)
- [Fast Read](../../FEATURES/FAST_READ.md) (RSVP — mặt đọc Full / Lite /
  Nghỉ; `RsvpHighlightCurrentLine` là highlight dòng Style 2, khác 6
  lớp ở đây)
- [Float Icon](../../FEATURES/FLOAT_ICON.md) (icon float — vòng đời,
  scroll ẩn ngay)
- Spec mac: repo `TranManhTuanLabs/TransPeek`,
  `docs/UI/UX_DESIGN/HIGHLIGHT_COLORS_UX_SPEC.md`
