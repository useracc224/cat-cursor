# Nhảy vào/ra và chế độ tự đi chơi (đã duyệt 2026-12-25)

**Mục đích:** mèo giống thú nuôi sống trên màn hình hơn là phụ kiện của con trỏ.

- **Bật:** nhảy vào từ một mép ngẫu nhiên, tiếp đất rồi mới chạy tới chuột. **Tắt / Thoát:** chạy tới mép gần nhất, nhảy ra, tối đa khoảng 2 giây.
- Nhiều màn hình: chỉ dùng mép không giáp màn hình khác.
- Menu: "Theo chuột" / "Tự đi chơi", nhớ cho lần mở sau.
- Tự đi chơi: trò ngẫu nhiên, không lặp hai lần liền; nghỉ nhiều hơn chạy. Không kéo cửa sổ, không đội file, không để ý chuột; bấm trúng mèo thì gừ gừ. Vặn âm lượng vẫn meow.

**Cách làm:** mỗi cảnh là một chuỗi bước `go` / `leap` / `hold` trong `Brain.swift`, dùng lại dáng sẵn có.
Không chọn: video/ảnh động dựng sẵn (nặng, không khớp hướng đi); mèo rình vồ con trỏ (vướng lúc làm việc).
