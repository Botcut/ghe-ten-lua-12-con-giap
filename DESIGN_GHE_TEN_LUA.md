# Thiết Kế Game: Ghế Tên Lửa — 12 Con Giáp (Bản v2.0)

> Phiên bản: **v2.0 (Đã chốt đầy đủ luật chơi, tên lá, animation & góc nhìn từng người)**
> Nguồn gốc: Biến thể từ nền **Mèo Nổ** trong project `d:\tiktik`.

---

## 1. Tổng Quan & Quy Tắc Chung Toàn Game
- **Thể loại:** Card party game 2–4 người chơi (có AI và sẵn sàng nối online) trên bàn 3D.
- **Bối cảnh:** Mỗi người chơi chọn 1 trong **12 Con Giáp chibi 3D**, bị cố định trên **Ghế Tên Lửa** quanh bàn bài.
- **Mục tiêu:** Trở thành con giáp **cuối cùng còn ngồi trên mặt đất** (chưa bị tên lửa phóng lên trời nổ thành pháo hoa hình con giáp).
- **Nhân vật:** Thuần túy **ngoại hình** (không kỹ năng riêng, không phân hệ).
- **Quy tắc góc nhìn & bí mật:**
  - **Tất cả animation của mọi lá bài** đều hiển thị cho **cả bàn cùng thấy** từ **góc nhìn của từng người chơi**.
  - Với các lá có thông tin bí mật (*`Nhắm mắt chọn bừa`*, *`Mượn thọ`*, *`Thiên nhãn`*, *`Tiết lộ cơ duyên`*, *`Chôn vùi kho báu`*): **chỉ người đánh nhìn thấy mặt bài / nội dung bản đồ**; người chơi khác nhìn thấy diễn hoạt nhân vật + các lá bài **úp / bôi đen**.

---

## 2. Danh Sách 12 Nhân Vật (12 Con Giáp 3D)
*(Giữ nguyên toàn bộ thiết kế tại `ZodiacCharacter3DBuilder.cs` — layout chọn lưới **6 × 2**)*

| ID | Con giáp | Tên hiển thị | Điểm nhấn chibi 3D |
|---:|---|---|---|
| 0 | Tý (Chuột) | Tý Tí Hon | Tai tròn to, mũ nồi đỏ, râu ngắn, đuôi cong hồng |
| 1 | Sửu (Trâu) | Sửu Chăm Chỉ | Sừng cong rộng, khoen mũi vàng, khăn vàng cổ |
| 2 | Dần (Hổ) | Dần Hổ Báo | Chữ 王 trên trán, vằn má, băng trán đỏ |
| 3 | Mão (Mèo) | Mão Mướp | Mèo mướp mặt tròn, vằn trán, vòng cổ chuông vàng |
| 4 | Thìn (Rồng) | Thìn Nhỏ | Sừng nhánh vàng, râu uốn, bờm lửa đỏ, vảy bụng |
| 5 | Tỵ (Rắn) | Tỵ Lạnh Lùng | Thân cuộn tròn, kính râm ngầu, nơ tím, lưỡi hồng |
| 6 | Ngọ (Ngựa) | Ngọ Phóng Khoáng | Bờm dựng nâu đậm, vệt trắng trán, khăn xanh bay |
| 7 | Mùi (Dê) | Mùi Bông Xù | Mây lông trán & vai trắng xù, sừng cong, chòm râu nhỏ |
| 8 | Thân (Khỉ) | Thân Tinh Nghịch | Mặt tim màu đào, tai vểnh, mũ lưỡi trai đội ngược |
| 9 | Dậu (Gà) | Dậu Sáng Sớm | Mào đỏ 3 chóp, mỏ vàng, nơ xanh ngọc, đuôi 3 màu |
| 10 | Tuất (Chó) | Tuất Trung Thành | Tai cụp mềm, lưỡi hồng thò nhẹ, vòng cổ xanh lá |
| 11 | Hợi (Heo) | Hợi Mũm Mĩm | Mũi hồng to rõ, kẹp lá xanh mầm trên đầu, đuôi xoắn |

---

## 3. Cơ Chế Cốt Lõi: Lửa × Dầu × Ngòi Theo Vòng Đánh

### 3.1. Trạng thái ghế & ngòi nổ (tính theo **đầu lượt vòng đánh**)
Mỗi ghế có:
- `fuseTurns`: **`0`** (an toàn), **`2`** (`NGÒI: 2`), **`1`** (`NGÒI: 1!`).
- `maxFuseMemory`: **`2`** mặc định; nếu ghế đang **`NGÒI: 1`** mà dùng `Dập Lửa` → tắt lửa an toàn nhưng **KHÔNG reset lại `2`** (lần sau cháy lại vẫn bắt đầu từ **`1`** và dây ngòi 3D giữ ngắn đúng 1 nửa). Chỉ khi dùng **`Dù Cứu Sinh`** nhận ghế mới thì mới reset đầy **`2/2`**.
- `isOiled`: **`false / true`** — dính **`Đổ Dầu`** ướt bóng lên ghế & tên lửa.

**Cách trừ ngòi (`2 → 1 → 0`):**
- Khi vừa rút trúng `Đốt Lửa` (không dập): ghế bật **`NGÒI: 2`** *(chưa phóng ngay, chưa trừ ngay)*.
- **Cứ mỗi khi vòng đánh quay lại đến ĐẦU lượt của người đang cháy**, `fuseTurns` mới trừ **`1`**.
  - `2 → 1`: người đó **vẫn được đánh trọn lượt này** để tìm cách cứu (`Dập Lửa`, `Ai biết gì đâu`...); cuối lượt **không** trừ kép.
  - `1 → 0`: **không được bốc hay đánh bài hành động nào nữa** → phóng thẳng lên trời! *(Ngoại lệ duy nhất: tự kích hoạt **`Dù Cứu Sinh`** nếu có trên tay.)*

### 3.2. Tương tác chí mạng: **Lửa × Dầu**
| Tình huống | Điều kiện | Kết quả |
|---|---|---|
| **`Đốt Lửa`** (ghế sạch) | `isOiled == false`, `fuseTurns == 0` | Quay cam ra sau tên lửa → dây ngòi bùng cháy → chọn **`Dập Lửa`** hoặc chịu **`Cháy Ngòi`**. |
| **`Đổ Dầu` — TH1** | `fuseTurns > 0` mà rút trúng **`Đổ Dầu`** | Dầu gặp lửa → **bùng cháy rực cả quả tên lửa**, **KHÔNG được dập / KHÔNG dù cứu sinh** → phóng thẳng lên trời! |
| **`Đổ Dầu` — TH2** | `fuseTurns == 0` mà rút trúng **`Đổ Dầu`** | **Chỉ đổ dầu, KHÔNG kích cháy** → ghế bật trạng thái `isOiled = true` cho cả bàn thấy. Nếu sau đó rút trúng **`Đốt Lửa`** khi chưa rửa sạch dầu → **cháy cả tên lửa lẫn người, KHÔNG được dập / KHÔNG dù cứu sinh** → phóng thẳng lên trời! |
| **`Tắm Xà Phòng`** | `isOiled == true` | Rửa sạch hoàn toàn lớp dầu (`isOiled = false`). |

### 3.3. Chuỗi Cinematic Phóng Tên Lửa 4 Cảnh (~5.6s)
- **Trường hợp loại hẳn (không có `Dù Cứu Sinh`, hoặc dính combo Dầu × Lửa):**
  1. **Cảnh 1 (`0.0–1.35s`):** Camera dưới đất quay anh hùng pha ghế rung mạnh rồi phụt lửa phóng thẳng lên trời.
  2. **Cảnh 2 (`1.35–2.65s`):** Đổi góc sau vai 1 người chơi khác ngước nhìn nạn nhân bay cao, nhỏ dần rồi **lóe sao 8 cánh `*PING!*` biến mất**.
  3. **Cảnh 3 (`2.65–4.00s`):** Camera gắn trên ghế quay thẳng xuống qua lưng nạn nhân thấy **Trái Đất tròn xanh** nhỏ dần phía dưới khi tiếp tục lao lên.
  4. **Cảnh 4 (`4.00–5.60s`):** Quay về góc thấp dưới đất thấy **tất cả người còn lại** *(chỗ nạn nhân trống trơn)* và trên bầu trời nạn nhân **nổ thành pháo hoa mang hình chính con giáp đó** (đủ 12 hình riêng).
- **Trường hợp tự kích hoạt `Dù Cứu Sinh` *(chỉ áp dụng khi bị `Đốt Lửa` phóng)*:**
  1. Cảnh 1 & 2 giống bình thường.
  2. **Cảnh 3 (Trái Đất):** Nhân vật **tháo đai nhảy ra khỏi ghế & bung chiếc dù lớn**.
  3. **Cảnh 4 (Dưới đất):** Toàn cảnh cả **3 người chơi còn lại** thấy nhân vật **đu dù từ trên trời đáp xuống**.
  4. **Hạ cánh & ghế mới:** Gần chạm đất thì **tháo dù**, rơi **"BỊCH!" bằng đít** → đưa ra **1 ghế mới + tên lửa mới reset đầy `2/2`**, ngồi vào chơi tiếp!

---

## 4. Danh Sách Chính Thức 22 Loại Lá Bài (**67 lá** cho bàn 4 người)

> **Đã loại bỏ khỏi game:** `Châm Lửa Sẵn`, `Giáp Cách Nhiệt`, `Đổi Ghế`, `Đẩy Ngòi`, `Đổi Tay Bài`, `Soi 3 & Xào Bài`, `Chặn Đòn Tấn Công` *(dùng chung nhóm 5 lá Chặn)*.

| # | Tên lá bài | SL (4 người) | Loại | Chức năng | Animation riêng (đồng bộ cả bàn) |
|---:|---|---:|---|---|---|
| 1 | **Đốt Lửa** | 3 (`n-1`) | Rút (Tự kích) | Châm ngòi ghế (`2` vòng, hoặc theo `maxFuseMemory`). Nếu đang *Dính Dầu* → cháy cả tên lửa & người, không dập/dù được. | **Quay cam ra phía sau ghế** rõ tên lửa & dây ngòi (cả bàn cùng thấy) → dây ngòi **bùng cháy** dữ dội. |
| 2 | **Đổ Dầu** | 3 | Rút (Tự kích) | **Chỉ đổ dầu, không tự kích cháy.** TH1 (đang cháy) → cháy rực tên lửa phóng luôn. TH2 (chưa cháy) → *Dính Dầu*; sau dính lửa cháy cả tên lửa & người phóng luôn. | Can dầu dội bóng lên ghế & tên lửa *(nếu đang cháy thì bùng lửa bao trùm toàn thân tên lửa rồi phóng ngay)*. |
| 3 | **Tắm Xà Phòng** | 4 | Cứu hộ | Xóa sạch trạng thái *Dính Dầu* (`isOiled = false`). | **Nhà tắm kính mờ di động** rơi **"RẦM"** sau lưng → con giáp vào tắm → cả bàn thấy **bóng đang kỳ cọ & vòi hoa sen phun nước** → sau **3s** bước ra sạch với **bong bóng xà phòng** bay quanh thân. |
| 4 | **Quạt Gió** | 3 | Gây áp lực | Mọi ghế **đang cháy** giảm `1` nấc ngòi (`2→1`, `1→0` phóng luôn). Không đảo chiều. | Người đánh **đi ra sau** từng người đang cháy → **móc chiếc quạt đứng cũ bị rè** từ túi Doraemon ra đặt xuống → quạt tự bật nút ***"cạch"***, rung lồng lạch cạch & quay tăng tốc *(tiếng quạt rè thật)* → **lửa bùng vọt to hơn** 1 phát! |
| 5 | **Dập Lửa** | 6 | Cứu hộ | Dập tắt `Đốt Lửa` (nhưng nếu đã cháy qua 1 vòng còn `1` thì **không reset `maxFuseMemory`** về `2`). | **Xô nước** trên đầu **dội ào xuống** ướt nhẹp cả người lẫn tên lửa → nhân vật **lắc người rũ nước** rồi **cầm quạt tay quạt** cho khô cả người và tên lửa. |
| 6 | **Dù Cứu Sinh** | 2 | Tự kích | **Tự động kích hoạt** khi bị **`Đốt Lửa`** phóng tên lửa *(không cứu combo Dầu × Lửa)*. | Phóng lên ngoài Trái Đất → **nhảy ra bung dù** → cả 3 người dưới đất thấy **đu dù đáp xuống** → tháo dù **rơi "BỊCH!" bằng đít** → ngồi vào **ghế + tên lửa mới reset đầy**. |
| 7 | **Nhóm 5 lá Chặn:**<br>• *Không pé ơi*<br>• *Anh sủi đây*<br>• *Amazing gút chóp em*<br>• *STOP* *(có biển báo STOP đỏ)*<br>• *Úm ba la zì bùm* | 5<br>*(mỗi tên 1 lá)* | Phản ứng *(Nope)* | **Cùng 1 chức năng:** ưu tiên kích trước khi đòn xảy ra để **hủy 1 lá hành động** đối thủ vừa đánh *(chặn đè nhau được; không hủy Đốt Lửa / Đổ Dầu / Dập Lửa / Dù Cứu Sinh)*. | Nhân vật **nhìn trái, nhìn phải** → **giơ 2 ngón tay ✌️** → **từ từ mờ dần tàng hình biến mất** *(meme peace out)*. Riêng lá `STOP` có hình **biển báo `STOP` đỏ bát giác**. |
| 8 | **Nhóm 3 lá Phản Đòn:**<br>• *Hoán đổi thân phận*<br>• *Vua lật kèo*<br>• *Ao nhâyyy* | 3<br>*(mỗi tên 1 lá)* | Phản ứng | **Ưu tiên kích TRƯỚC khi animation tấn công nổ:** tráo vị trí với người vừa tấn công để **họ ăn trọn đòn & animation của chính mình**, xong đổi lại chỗ cũ! | Hai nhân vật **lập tức tráo chỗ** → **người tấn công hứng trọn đòn nổ/đạn bắn** → hoàn tất thì **tráo về ghế cũ**. |
| 9 | **Niềm vui nhân đôi** | 4 | Tấn công *(thường)* | Kết thúc lượt không rút, ép **người kế tiếp** đi `2` lượt *(cộng dồn được: `2 → 4 → 6...`)*. | Người đánh **tặng hộp quà thắt nơ** cho người kế tiếp → mở nắp ***"BÙM!"*** **mặt đen thui khói nghi ngút**, hiện **`x2`**. *(Nếu bị `Chặn` hoặc `Phản Đòn` thì phản ứng chạy trước!)* |
| 10 | **Phát súng bất ngờ** | 3 | Tấn công *(chỉ định)* | Kết thúc lượt không rút, **chọn 1 đối thủ** nhận **2 lá trên đỉnh chồng rút** *(không tự cộng dồn lên nhau — **CHỈ** cộng dồn khi đang dính `Niềm vui nhân đôi`!)*. | Nhân vật **chỉ tay** → **tia laser đỏ từ xa** chiếu thẳng vào đầu mục tiêu → ***"PẰNG!"*** **camera cắt ra xa** lộ **xạ thủ bắn tỉa** bắn **2 lá bài từ chồng rút** thẳng vào tay người trúng. *(Nếu có `Đốt Lửa`/`Đổ Dầu` trong 2 lá đó thì kích hoạt ngay!)* |
| 11 | **Ai biết gì đâu** | 4 | Bỏ lượt *(Skip)* | Kết thúc lượt ngay không cần rút bài. | **3 animation ngẫu nhiên:** (1) giả vờ nghe điện thoại, nhìn ra ngoài **huýt sáo**; (2) giả vờ **mắc ẻ ôm bụng chạy ra ngoài** rồi về; (3) **khua tay múa chân giả ngốc**. |
| 12 | **Ăn mày** | 3 | Mượn cấp 1 | Chọn 1 đối thủ; **đối thủ tự chọn 1 lá** đưa cho bạn. | Người đánh **chìa cái đĩa ngửa ra**, **nở nụ cười thật tươi** → đối thủ **đặt 1 lá lên đĩa** rồi **giơ ngón giữa** *(che pixel meme nếu cần)*. |
| 13 | **Nhắm mắt chọn bừa** | 2 | Mượn cấp 2 | Chọn 1 đối thủ; bài đối thủ úp/bôi đen, **bạn bốc mù ngẫu nhiên 1 lá**. | Người đánh **làm phép thuật hất tay lên** → bài đối thủ **bay tới trước mặt & bị bôi đen** để chọn ngẫu nhiên → chọn xong **bay về lại** tay đối thủ. |
| 14 | **Mượn thọ** | 2 | Mượn cấp 3 | Chọn 1 đối thủ; **xem toàn bộ bài đối thủ** rồi tự tay chọn đúng 1 lá muốn lấy. | Đeo **Găng Vô Cực** có **5 viên đá sáng** → **búng tay *"TÁCH!"*** → bài đối thủ hiện ra trước mắt *(đối thủ khác chỉ thấy bài úp)* → chọn xong **búng tay lần 2** → hiệu ứng **tua ngược thời gian**. |
| 15 | **Thiên nhãn** | 2 | Soi 5 lá | Xem bí mật **5 lá trên đỉnh** chồng rút *(không đổi chỗ)*. | **Con mắt cơ khí khổng lồ** mở trên bầu trời → chiếu tia **nhìn xuyên thấu từng lá một** *(bài nằm nguyên trên chồng)* → bấm ***"Tiếp"*** cho đủ 5 lá. |
| 16 | **Tiết lộ cơ duyên** | 2 | Soi 3 + Xếp | Xem bí mật **3 lá trên đỉnh** rồi **tự do đổi vị trí 3 lá đó**. | **Ông Bụt** hiện ra bên cạnh làm phép cho **3 lá đầu bay lên** *(chỉ người đánh thấy mặt)* → sắp xếp xong **3 lá bay về** đúng thứ tự mới. |
| 17 | **Chôn vùi kho báu** | 2 | Soi 3 + Đáy | Xem bí mật **3 lá trên đỉnh** rồi **chọn 1 lá đẩy xuống đáy chồng rút**. | **Hòm kho báu** rơi xuống → mở lấy **bản đồ ghi 3 lá & vị trí** → chọn 1 lá → **đem chôn hòm**, lá đó **lặng lẽ trượt xuống đáy** không ai biết. |
| 18 | **Đảo Chiều** | 3 | Điều khiển | Chỉ **đảo chiều vòng chơi** (`↻ ↔ ↺`). | **Mặt đất/mặt bàn** hóa thành **mặt gương / mặt nước** → **lật xoay 1 vòng** → đổi hướng mũi tên vòng đánh. |
| 19 | **Xáo trộn tương lai** | 4 | Điều khiển | Xáo trộn ngẫu nhiên toàn bộ chồng rút. | Mở **vòng xoáy đồng hồ/thời gian** trên chồng rút → toàn bộ lá bay tách ra xoay trộn mù mịt rồi hạ *"cạch"* xuống bàn. |
| 20 | **Mò kim đáy bể** | 3 | Rút đáy | Kết thúc lượt bằng cách **rút lá cuối cùng dưới đáy chồng rút**. | Nhân vật **bắn ra sợi tơ nhện** dính vào lá cuối chồng bài rồi **kéo tuột về tay**. |
| 21 | **Chích điện** | 2 | Tấn công *(rủi ro)* | Kết thúc lượt không rút, ép người kế tiếp bốc từng lá liên tiếp — **mỗi lá an toàn có 50% bị giật điện phải bốc tiếp** *(dừng khi thoát hoặc dính `Đốt Lửa`/`Đổ Dầu`)*. Ưu tiên `Chặn` & `Phản Đòn` trước khi giật; **trong lúc đang bị giật, nếu bốc được `Chặn` hoặc `Phản Đòn` thì vẫn được đánh ngay để thoát (hoặc phản ngược sang người chích)!** | **2 bóng đen to lớn** tiến tới **đứng hai bên ghế** *(không trùm đầu để còn thấy bài bốc)* → **dí dùi cui điện chích *"TẸT TẸT TẸT!"*** → nhân vật **giật nhấp nháy giữa bộ xương và ánh sáng xanh của điện** *(nháy điện lại mỗi lần bị giật tiếp)*. |
| 22 | **Hồi chiều trời mưa** | 2 | Thiên tai *(ngẫu nhiên)* | Kết thúc lượt không rút; **chọn ngẫu nhiên 1 người bất kỳ còn sống *(kể cả người đánh)*** bị sét đánh phải **bốc `5` lá** từ chồng bài *(có `Đốt Lửa`/`Đổ Dầu` thì kích ngay)*. **KHÔNG thể Chặn, KHÔNG thể né, KHÔNG thể Phản Đòn!** | Bầu trời tối sầm, **mưa rơi xối xả** → **tất cả người chơi còn sống bật ô lên che** → **tia sét *"ĐOÀNG!"*** giáng ngẫu nhiên vào **1 người** *(ô cháy xém, bốc khói, hiện **`x5`**)*. |

> **Tổng cộng (4 người):** `3+3+4+3+6+2+5+3+4+3+4+3+2+2+2+2+2+3+4+3+2+2 = 67 lá`.
> **Chia đầu ván:** mỗi người nhận **`1 Dập Lửa` + `5` lá hành động ngẫu nhiên**; phần còn lại trộn với **`3 Đốt Lửa` + `3 Đổ Dầu`** làm chồng rút.

---

## 5. Kế Hoạch Âm Thanh Thực Tế Bổ Sung (tải từ Mixkit / Freesound)
*(Toàn bộ dùng bản thu thực tế, cắt & chuẩn hóa bằng `ffmpeg` vào `Assets/Resources/RocketAudio/`)*
- **`Quạt Gió`:** tiếng bật công tắc *"cạch"* + **tiếng quạt đứng cũ rè khởi động** + lửa bùng `phừng`.
- **`Tắm Xà Phòng`:** tiếng buồng tắm rơi *"RẦM"*, **vòi hoa sen phun nước**, bong bóng xà phòng.
- **`Dập Lửa`:** tiếng **xô nước dội ào**, lửa tắt xèo xèo, rũ nước / quạt tay.
- **`Dù Cứu Sinh`:** tiếng bung dù *phập*, gió đáp xuống, rơi *"BỊCH!"*.
- **`Niềm vui nhân đôi`:** tiếng mở hộp quà + **tiếng nổ *"BÙM!"* hài hước**.
- **`Phát súng bất ngờ`:** tiếng **khóa laser đỏ** + **tiếng súng bắn tỉa *"PẰNG!"*** + bài bay vèo.
- **`Phản Đòn` (3 lá):** tiếng tráo/dịch chuyển tức thời *whoosh*.
- **`Mượn thọ`:** tiếng nạp năng lượng đá, **tiếng búng tay *"TÁCH!"***, tua ngược thời gian.
- **`Chặn` (5 lá meme):** tiếng meme fade-out biến mất + tiếng biển báo/còi nhẹ cho `STOP`.
- **`Ai biết gì đâu`:** tiếng **huýt sáo** *(biến thể 1)*, chạy lạch bạch *(biến thể 2)*, boing hài *(biến thể 3)*.
- **`Thiên nhãn`:** tiếng cơ khí mở mắt + quét tia scan.
- **`Tiết lộ cơ duyên`:** tiếng phép thuật Ông Bụt.
- **`Chôn vùi kho báu`:** tiếng hòm gỗ rơi, mở bản đồ giấy, đào đất chôn.
- **`Mò kim đáy bể`:** tiếng bắn tơ nhện *thwip* + kéo vù.
- **`Đảo Chiều`:** tiếng mặt gương / nước lật xoay.
- **`Ăn mày`:** tiếng đặt đĩa / xu leng keng.
- **`Chích điện`:** tiếng **dùi cui / tia điện giật *"TẸT TẸT!"*** thực tế.
- **`Hồi chiều trời mưa`:** tiếng **mưa rào** + tiếng **sét đánh *"ĐOÀNG!"*** thực tế.
