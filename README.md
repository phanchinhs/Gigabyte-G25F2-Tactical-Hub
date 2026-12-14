# GIGABYTE G25F 2 — Tactical OSD & Valorant Crosshair Hub v2.2

Bộ phần mềm điều khiển màn hình **OSD Sidekick / Game Assist** và **Lớp phủ Tâm ngắm Pixel-Perfect 1:1 (hỗ trợ nhập/xuất trực tiếp Mã tâm Valorant)** được thiết kế chuyên biệt cho màn hình **Gigabyte G25F 2 (200Hz SS IPS)** — đồng thời **tương thích hoàn toàn với thiết lập Đa màn hình (Dual / Triple Monitor) và mọi thương hiệu màn hình trên Windows 10/11**.

![Giao diện chính — Tâm Ngắm Pixel-Perfect 1:1 & Mã Tâm Valorant](docs/images/01_crosshair_valorant_studio.png)

---

## Điểm nổi bật trong phiên bản v2.0

* **Động cơ dựng tâm Pixel-Perfect 1:1 (`WriteableBitmap` `321×321` BGRA32):** Vẽ trực tiếp từng điểm ảnh phần cứng thay vì vector sub-pixel, đảm bảo **tâm chữ thập / tâm cộng (`+`) cân xứng gương 100% ở cả 4 nhánh Trái – Phải – Trên – Dưới** trên mọi độ dày chẵn (`2px, 4px...`) lẫn lẻ (`1px, 3px...`) và không bị méo ở mọi mức phóng đại Windows DPI (`100%`, `125%`, `150%`).
* **Nhập & Xuất trực tiếp Mã Tâm Valorant (`0;P;...` & `0;s;1;P;...`):** Hỗ trợ đầy đủ bảng màu Valorant (`c;0..8`), mã màu HEX tùy chỉnh (`u;RRGGBBAA`), viền đen (`h, t, o`), chấm giữa (`d, z, a`), thanh trong tách ngang/dọc (`0b, 0t, 0l, 0v, 0g, 0o, 0a`) và thanh ngoài (`1b, 1t, 1l, 1v, 1o, 1a`).
* **Đổi Tỉ Lệ Màn Hình & Độ Phân Giải Bắn Game 1 Chạm (`1280×720` / `4:3 Stretched` — Mới trên v2.2):**
  * Chuyển nhanh giữa độ phân giải bắn FPS (**`1280×720` 16:9 Valorant HD**, **`1280×960` / `1400×1050` / `1024×768` 4:3 Stretched**, **`1280×1024` 5:4**) và độ phân giải gốc **`1920×1080`** ngay bằng phím tắt **`Alt + R`** mà vẫn giữ tần số quét tối đa (`Hz`) và kéo giãn toàn màn không viền đen (`DMDFO_STRETCH`).
  * **Tự động căn lại tọa độ Tâm ngắm & HUD chính giữa màn hình mới** ngay khoảnh khắc đổi độ phân giải (`SystemEvents.DisplaySettingsChanged`), hỗ trợ tự đổi sang `1280×720` khi mở VALORANT và tự trả về `1920×1080` khi thoát game.
  * Tích hợp sẵn **Khóa an toàn Anti-Cheat** (vô hiệu hóa Eagle Eye mặc định để bảo vệ tài khoản VALORANT / CS2).
* **Chống ẩn Tâm ngắm & Phím tắt trong VALORANT / Game DirectX 11–12:**
  * Tự động phát hiện và chuyển cấu hình hiển thị VALORANT sang **Toàn màn hình cửa sổ (`Windowed Fullscreen`)** + tắt cờ **Windows 11 DirectFlip (`SwapEffectUpgradeEnable=0`)** để Windows DWM luôn vẽ lớp phủ trên cùng mà không cần tiêm DLL (an toàn 100% với Riot Vanguard).
  * Bộ giữ thứ tự lớp phủ **`OverlayWin32Helper` (`WS_EX_TOPMOST` + `EVENT_SYSTEM_FOREGROUND` + `GW_HWNDPREV`)** tự động đẩy tâm ngắm và HUD lên trên ngay khoảnh khắc Alt-Tab vào game.
  * **Bộ giữ màu Black Equalizer & Bộ đọc phím tắt kép** đảm bảo màu sắc không bị DirectX reset và phím `F6 / F7 / F8 / F9 / Alt+Z` luôn ăn ngay trong trận.
* **Trọn bộ Gigabyte Game Assist & Eagle Eye:** Bổ sung đầy đủ **Gaming Timer** (đếm ngược 45s Spike Valorant / 40s Bomb CS2 / mục tiêu), **Gaming Counter** (`F7` cộng mạng hạ gục), **Refresh Rate HUD** (báo tần số quét Hz thực tế), **Display Alignment** (vạch căn ghép đa màn hình) và kính ngắm phóng đại trung tâm **Eagle Eye (`Alt + Z`)**.
* **System Dashboard HUD:** Theo dõi trực tiếp `% tải CPU`, `dung lượng RAM`, `tần số quét Hz` và `đồng hồ thời gian thực` ngay trên góc màn hình chơi game với mức tiêu thụ tài nguyên xấp xỉ `0%`.
* **Điều khiển Hiển thị Lai Kép (Hybrid DDC/CI + GPU Color LUT `0ms`):** Điều khiển Độ sáng, Độ tương phản, **Black Equalizer (Tăng sáng góc tối FPS)**, **Low Blue Light (Lọc ánh sáng xanh)**, Cân màu 3 kênh R/G/B, Âm lượng loa màn và Cổng tín hiệu HDMI/DP mà **không cần cáp USB Upstream**.

---

## Kiểm chứng Độ đối xứng Pixel 1:1 (Tâm Cộng `+` & Tâm Valorant)

Khác với cách vẽ hình chữ nhật phụ thuộc DPI thông thường dễ làm nhánh phải/dưới bị lệch `1px` so với nhánh trái/trên, bộ dựng `CrosshairRenderer` sử dụng trục đối xứng chẵn/lẻ đồng nhất và bộ đệm mặt nạ hai pha (vẽ lớp viền đen bao ngoài trước, phủ lớp màu bên trong sau để tâm cộng khít `0o;0` không bị vạch đen cắt ngang giao điểm):

![Kiểm chứng độ đối xứng Pixel 1:1 phóng đại 6x](docs/images/06_crosshair_pixel_symmetry_showcase.png)

---

## Chi tiết 5 Phân hệ Chức năng & Hình ảnh Minh họa

### 1. Tâm Ngắm & Mã Tâm Valorant (Crosshair Studio)
![Tab 1 — Crosshair & Valorant Studio](docs/images/01_crosshair_valorant_studio.png)

* **Thư viện 10 mẫu tâm Pro cài sẵn:** *TenZ Cyan Classic*, *Aspas White Mini*, *Demon1 Outlined 1px*, *Yay Solid White Plus (+)*, *Scream Headshot Dot*, *Boaster Green*, *f0rsakeN Box*, *Shuriken* và 2 mẫu *Gigabyte Tactical Circle*.
* **Quản lý bộ sưu tập:** Đổi tên, nhân bản, xóa, hoặc **Xuất / Nhập toàn bộ gói tâm ra file `.JSON`** để sao lưu và chia sẻ cho bạn bè.
* **Khung xem trước Pixel 1:1 kèm chế độ `Soi 4x`:** Phóng đại 4 lần ngay trên giao diện và thử trực tiếp trên 4 loại nền bản đồ (*Tối*, *Tường cát Ascent/Haven*, *Bầu trời*, *Trắng Flashbang*).
* **Tính năng mở rộng vượt giới hạn OSD phần cứng:** Tâm Chữ T, Tâm Chữ X chéo 45°, Vòng tròn bao tâm, Đổi màu Cầu vồng RGB (Chroma), Nạp ảnh tâm `.PNG` riêng và Dịch tọa độ tâm `X / Y` (`-200px` đến `+200px`).

---

### 2. Hỗ Trợ Chiến Thuật Game Assist & Kính Ngắm Eagle Eye
![Tab 2 — Game Assist & Eagle Eye](docs/images/02_game_assist_eagle_eye.png)

* **Gaming Timer (`F6`):** Đồng hồ bấm giờ đếm ngược hoặc đếm xuôi ghim trên góc màn hình; có nút chọn nhanh `45s (Spike Valorant)`, `40s (Bomb CS2)`, `2:00`, `5:00`, tự chuyển màu đỏ cảnh báo khi còn dưới 10 giây.
* **Gaming Counter (`F7`):** Bộ đếm sự kiện/mạng hạ gục hiển thị nhãn tùy chỉnh (`KILLS`, `ROUND`, `STREAK`...), bấm `F7` ngay trong trận để tăng `+1`.
* **Refresh Rate & Display Alignment:** Hiển thị tần số quét thực tế của màn hình trên góc HUD và bật thước căn viền khi ghép nhiều màn hình.
* **Eagle Eye (`Alt + Z`):** Kính ngắm phóng đại vùng trung tâm màn hình từ `1.5x` đến `4.0x` theo thời gian thực (sử dụng cờ `WDA_EXCLUDEFROMCAPTURE` của Windows 10/11 giúp phóng đại hình ảnh sạch bên dưới mà không bị lặp khung hình). Có chế độ **chỉ bật phóng đại khi đang giữ Chuột Phải**.

---

### 3. Bảng Theo Dõi Phần Cứng — System Dashboard HUD
![Tab 3 — System Dashboard HUD](docs/images/03_system_dashboard_hud.png)

* Hiển thị trực quan 3 thẻ thông số thời gian thực: **Tải Vi Xử Lý (CPU %)**, **Bộ Nhớ RAM (GB & %)** và **Chế Độ Màn Hình Hiện Tại (Hz & Độ phân giải)**.
* Tùy chọn ghim thanh **System Dashboard Overlay** xuyên chuột lên 1 trong 4 góc màn hình với thanh trượt điều chỉnh độ đậm nền HUD (`30% – 100%`).

---

### 4. Điều Khiển Màn Hình OSD, Black Equalizer & Màu Sắc
![Tab 4 — Monitor OSD & Color Control](docs/images/04_monitor_osd_color_control.png)

* **6 Chế độ Hình ảnh Chiến thuật 1 chạm:**
  1. **FPS / Valorant:** Nâng `Black Equalizer = 15` làm sáng rõ các góc tối mà không gây cháy sáng vùng trời.
  2. **CS2 Visibility:** Tăng độ tương phản giúp nhận diện viền nhân vật rõ hơn.
  3. **MOBA / Arena Vivid:** Cân bằng độ sáng & chi tiết bản đồ.
  4. **Chuẩn màu sRGB 100%:** Đưa đường cong màu về tuyến tính gốc `1:1`.
  5. **Cinema / Phim ảnh:** Tông màu ấm dịu và chiều sâu tương phản cao.
  6. **Đọc sách / Ban đêm:** Giảm sáng và kích hoạt bộ lọc ánh sáng xanh.
* **Thanh trượt tức thì (`0ms`):** Chỉnh Độ sáng, Độ tương phản, Black Equalizer (`0–20`), Lọc sáng xanh (`0–10`), 3 kênh màu `Red / Green / Blue Gain`, Âm lượng loa màn hình và chuyển cổng `DP / HDMI 1 / HDMI 2` (khi màn bật DDC/CI).

---

### 5. Tương Thích Đa Màn Hình, Đổi Tần Số Quét (Hz) & Phím Tắt
![Tab 5 — Multi-Monitor Compatibility & Refresh Rate](docs/images/05_multi_monitor_compatibility.png)

#### Phần mềm có tương thích cho nhiều màn hình và các hãng màn hình khác không?
**CÓ — Tương thích 100%!** Kiến trúc phần mềm được xây dựng độc lập với phần cứng khóa hãng:

| Tính năng | Gigabyte G25F 2 / AORUS | Màn hình hãng khác (ASUS, LG, Samsung, MSI, AOC, Dell, BenQ...) | Màn hình Laptop tích hợp | Thiết lập Đa màn hình (2–4 màn) |
| :--- | :---: | :---: | :---: | :---: |
| **Tâm ngắm Pixel-Perfect 1:1 & Mã Valorant** | Đầy đủ | Đầy đủ | Đầy đủ | Chọn hiển thị trên bất kỳ màn nào |
| **Game Assist (Timer, Counter, Hz, Alignment)** | Đầy đủ | Đầy đủ | Đầy đủ | Định vị độc lập theo từng màn |
| **Kính ngắm Eagle Eye & System Dashboard** | Đầy đủ | Đầy đủ | Đầy đủ | Đầy đủ |
| **Black Equalizer, Low Blue Light, RGB (GPU LUT)** | Đầy đủ (`0ms`) | Đầy đủ (`0ms`) | Đầy đủ (`0ms`) | Áp dụng riêng cho màn đang chọn |
| **Đổi nhanh Tần số quét (`60Hz` / `144Hz` / `200Hz`)** | Đầy đủ | Đầy đủ | Đầy đủ | Đổi riêng từng màn hình |
| **Điều khiển đèn nền gốc & Cổng HDMI/DP (DDC/CI)** | Hỗ trợ (khi bật DDC/CI) | Hỗ trợ mọi màn chuẩn VESA DDC/CI | Dùng qua GPU LUT | Điều khiển riêng từng màn |

---

## Tổ hợp Phím tắt Toàn cục (Dùng ngay trong Game)

| Phím tắt | Chức năng |
| :---: | :--- |
| **`F8`** | Bật / Tắt nhanh lớp phủ Tâm ngắm trên màn hình |
| **`F9`** | Chuyển nhanh sang Mẫu tâm ngắm kế tiếp trong thư viện |
| **`Alt + R`** | Chuyển đổi qua lại **Độ phân giải Game (`1280×720` / `4:3 Stretched`) ↔ Độ phân giải Gốc (`1920×1080`)** |
| **`F6`** | Bắt đầu / Tạm dừng đồng hồ **Gaming Timer** |
| **`F7`** | Cộng `+1` nhanh vào bộ đếm **Gaming Counter** |
| **`Alt + Z`** | Bật / Tắt kính ngắm phóng đại **Eagle Eye** |
| **`F10`** | Ẩn / Hiện nhanh cửa sổ điều khiển chính |

> **Lưu ý khi chơi game:** Để lớp phủ Tâm ngắm và Game Assist luôn hiển thị nổi bên trên trò chơi mà không can thiệp vào file game (an toàn 100% với Riot Vanguard / Easy Anti-Cheat / VAC), hãy đặt chế độ hiển thị hình ảnh trong game ở **Borderless Windowed (Cửa sổ không viền)**.

---

## Cài đặt & Cách chạy

### Cách 1: Chạy trực tiếp bản biên dịch sẵn
1. Tải thư mục dự án về máy (Windows 10 / Windows 11 64-bit có `.NET 9 Desktop Runtime`).
2. Chạy trực tiếp **`GigabyteG25F2Hub.exe`** (hoặc **`Chay_Gigabyte_G25F2_Hub.bat`**).

### Cách 2: Tự biên dịch từ mã nguồn (`Source/`)
```powershell
dotnet publish .\Source\GigabyteG25F2Hub.csproj -c Release -o .
.\GigabyteG25F2Hub.exe
```

### Kiểm tra tự động độ đối xứng điểm ảnh & phần cứng màn hình
```powershell
.\GigabyteG25F2Hub.exe --self-test
```

---

## Cấu trúc Thư mục Dự án

```text
Gigabyte-G25F2-Hub/
├── GigabyteG25F2Hub.exe            # Ứng dụng thực thi chính trên Windows
├── Chay_Gigabyte_G25F2_Hub.bat     # Script khởi chạy nhanh 1 chạm
├── README.md                       # Tài liệu hướng dẫn & kiến trúc tương thích
├── docs/
│   └── images/                     # Hình chụp minh họa thực tế toàn bộ 5 phân hệ
└── Source/                         # Mã nguồn .NET 9 WPF
    ├── App.xaml / App.xaml.cs
    ├── MainWindow.xaml / MainWindow.xaml.cs
    ├── Models/
    │   └── CrosshairProfile.cs     # Cấu trúc dữ liệu Tâm ngắm & Game Assist HUD
    ├── Overlay/
    │   ├── CrosshairOverlayWindow.cs   # Lớp phủ tâm ngắm 1:1 xuyên chuột + ADS Hide
    │   ├── TacticalHudOverlayWindow.cs # Lớp phủ Timer, Counter, Hz, Dashboard
    │   └── EagleEyeOverlayWindow.cs    # Kính ngắm phóng đại Eagle Eye
    └── Services/
        ├── CrosshairRenderer.cs        # Bộ dựng bitmap BGRA32 đối xứng gương 100%
        ├── ValorantCodeParser.cs       # Bộ giải mã & xuất mã tâm Valorant 0;P;...
        ├── MonitorDdcService.cs        # Giao tiếp màn hình DDC/CI + GPU Color LUT + Hz
        ├── GlobalHotkeyService.cs      # Đăng ký phím tắt toàn cục Win32
        └── ProfileStorageService.cs    # Lưu trữ & Xuất/Nhập gói tâm .JSON
```
