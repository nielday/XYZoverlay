# XYOverlay - Lưới X/Y cho ô chỉnh hình AION 2

Lưới trong suốt đè lên các ô kéo 2 chiều trong Customization (Chest Position, Lip Size,
Lip Corner Position, Lighting Position...). Nhập X/Y (0-100, như trang aion2.dbmod.net),
tool vẽ dấu ngắm vàng, bạn kéo núm của game tới đúng dấu ngắm.

## Tải về

Vào mục [Releases](https://github.com/nielday/XYZoverlay/releases/latest), tải `XYOverlay.zip`,
giải nén rồi mở `XYOverlay.exe` (không cần cài gì). Nếu Windows hiện "Windows protected your PC"
thì bấm "More info" > "Run anyway" (file chưa ký số).

Game phải chạy ở chế độ cửa sổ hoặc toàn màn hình không viền (borderless) thì lưới mới hiện được trên game.

Dùng được với mọi độ phân giải (Full HD 1920x1080, 2K 2560x1440, 4K...): lưới tự co theo chiều cao
màn hình. Mở lần đầu lưới nằm ở ô Chest Position; nếu lệch (UI game để tỉ lệ khác, màn hình phụ...)
thì kéo lưới lại gần ô rồi bấm "Bắt vào ô gần nhất".

## Cách dùng

1. Kéo lưới tới gần ô cần chỉnh rồi bấm "Bắt vào ô gần nhất" (Ctrl+Alt+S): tool tự khớp khung vàng
   vào đúng ô. Có thể chỉnh tay: kéo lưới, kéo cạnh để đổi cỡ, hoặc các nút ← ↑ ↓ → và − +
   (mỗi lần 1 px, giữ Shift khi bấm: 10 px).
2. Nhập X và Y (có thể có số lẻ, ví dụ 20.5).
3. Bấm Ctrl+Alt+L để khóa: chuột bấm xuyên qua lưới, kéo núm của game tới dấu ngắm.
   Bấm Ctrl+Alt+L lần nữa để mở chỉnh lại.

| Phím tắt | Việc |
|---|---|
| Ctrl+Alt+L | khóa / mở lưới |
| Ctrl+Alt+H | ẩn / hiện lưới |
| Ctrl+Alt+S | bắt vào ô gần nhất |

Khung vàng là nơi TÂM núm đi tới được: núm kéo sát góc thì tâm núm nằm đúng góc khung.
X tăng từ trái sang phải, Y tăng từ dưới lên trên.

Tool chỉ vẽ lưới và chụp màn hình quanh lưới để tìm ô; không đọc hay ghi gì vào game.
Cài đặt (vị trí, cỡ, số đã nhập) lưu ở `%AppData%\XYOverlay\settings.json`.

## Tự build

Cần .NET 10 SDK, Windows.

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
