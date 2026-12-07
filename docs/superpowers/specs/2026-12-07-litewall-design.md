# LiteWall — Tasarım Dokümanı

**Tarih:** 2026-12-07  
**Durum:** Onaylandı  
**Hedef Platform:** Windows 10 / Windows 11 (Build 26300 / 24H2+ uyumlu, x64)  
**Teknoloji:** C# (.NET 8 Windows) + Win32 API + `libmpv`

---

## 1. Amaç ve Neden (Intent & Why)

Mevcut canlı duvar kağıdı uygulamaları (özellikle Wallpaper Engine) bilgisayarı fazla yoruyor ve topluluk/atölye tabanlı içerikler güvenlik ile performans açısından risk oluşturuyor.

**LiteWall**, kullanıcının yalnızca kendi indirdiği yerel videolardan oluşan kişisel kütüphanesini Windows masaüstünde arka plan olarak oynatan, kaynak tüketimi (özellikle RAM, CPU ve oyun sırasında GPU) "açık mı kapalı mı belli olmayacak" kadar düşük bir masaüstü uygulamasıdır.

---

## 2. Hedefler, Hedef Dışı Konular ve Anti-Hedefler

### Hedefler (Goals)
* **Ultra düşük kaynak kullanımı:** Arka planda kütüphane penceresi kapalıyken ~25–45 MB RAM, %0–1 CPU, donanım destekli GPU video çözme (`d3d11va`).
* **Kapsayıcı video format desteği:** MP4, MKV, WebM, MOV, AVI, HEVC, VP9, AV1 gibi yerel video dosyalarını ek codec paketi aramadan oynatabilme.
* **Bağımsız çoklu monitör yönetimi:** Her monitöre ayrı video atama, aynı videoyu verme veya istenen monitörü tamamen kapatıp normal duvar kağıdında bırakma.
* **Akıllı duraklatma (Auto-Pause):** Tam ekran/maksimize pencerede (monitör bazlı), ekran kilitliyken, monitör kapalıyken ve pil modundayken oynatmayı otomatik durdurma.
* **Sıfır arka plan arayüz belleği:** Normalde yalnızca Sistem Tepsisinde (System Tray) çalışma; kütüphane penceresi kapatıldığında tüm UI ve küçük resim belleklerinin tamamen serbest bırakılması.
* **Windows 11 24H2/25H2+ (Build 26300) uyumu:** Güncel Windows masaüstü pencere hiyerarşisinde ikonların arkasında, görev çubuğunu ve masaüstü etkileşimlerini bozmadan çalışma.
* **Temiz kapanış:** Uygulama kapandığında masaüstünde donmuş video karesi bırakmadan Windows duvar kağıdını temizce yenileme.

### Hedef Dışı Konular (Non-Goals)
* Çevrimiçi mağaza, topluluk videoları, Steam Workshop, internet bağlantısı veya telemetri.
* Web sayfası, 3D shader, etkileşimli HTML/JavaScript veya oyun motoru tabanlı duvar kağıtları.
* Video düzenleme veya yerleşik video indirme araçları.
* macOS / Linux desteği.

### Anti-Hedefler (Anti-Goals — Teknik olarak çalışsa bile başarısızlık sayılır)
* Kütüphane penceresi kapatıldıktan sonra UI/thumbnail nesnelerinin RAM'de kalması.
* Oyun veya tam ekran video izlerken arka plan videosunun GPU/CPU tüketmeye devam edip FPS düşürmesi.
* Uygulama kapandığında veya Explorer yeniden başladığında masaüstünde siyah ekran ya da donmuş kare kalması.
* Farklı DPI ölçeklemeli monitörlerde videonun taşması, kesilmesi veya yanlış ekranda açılması.

---

## 3. Hedef Ortam ve Kısıtlar

* **İşletim Sistemi:** Windows 11 Build 26300 (x64) üzerinde doğrulanmış; Windows 10 1903+ ve Windows 11 22H2–25H2+ uyumlu.
* **Çalışma Zamanı:** `.NET 8.0-windows` (x64). (Hedef makinede henüz `.NET 8 SDK` kurulu değil; geliştirme başında `winget` ile kurulacak.)
* **Harici Native Bağımlılık:** `libmpv-2.dll` (x64, uygulama çıktı klasöründe tek dosya olarak yer alır).
* **Yönetici İzni Gerektirmez:** Tüm ayarlar `%AppData%\LiteWall\` altında tutulur; Windows başlangıcı `HKCU\...\Run` üzerinden kullanıcı düzeyinde yapılır.
* **DPI Farkındalığı:** Uygulama manifesti `PerMonitorV2` DPI aware olarak yapılandırılır.

---

## 4. Değerlendirilen Yaklaşımlar

| Yaklaşım | Özet | Tahmini Arka Plan RAM | Artıları | Eksileri |
|---|---|---|---|---|
| **1. Tek Süreç: Win32/WinForms + `libmpv` *(Seçilen)*** | Sistem tepsisi + Win32 monitör pencereleri + doğrudan `libmpv-2.dll` P/Invoke + isteğe bağlı koyu temalı WinForms kütüphane penceresi | ~25–45 MB | Tüm formatlar (MP4/MKV/WebM/AV1/HEVC), tek süreç basitliği, anında açılış, düşük RAM, Shell Thumbnail API ile sıfır ek yük | Klasörde `libmpv-2.dll` bulunur; koyu tema için özel çizim gerekir |
| **2. Windows Media Foundation + Direct3D 11** | Harici DLL olmadan saf Windows yerel API'leri | ~15–30 MB | Sıfır harici bağımlılık, en küçük dosya boyutu | Varsayılan olarak sadece H.264; WebM/MKV/AV1 için ek codec gerekir ("en kapsayıcı" hedefini bozar) |
| **3. İki Süreç: `libmpv` Servisi + Ayrı WPF Arayüzü** | Arka planda küçük oynatıcı + Named Pipe IPC + açılıp kapanan WPF penceresi | ~20–40 MB (kapalı), ~80–110 MB (açık) | Modern WPF UI + tam süreç izolasyonu | IPC ve iki süreç yönetimi gereksiz karmaşıklık ekler |

**Seçim:** Kullanıcı **Yaklaşım 1**'i seçti — format kapsayıcılığı, tek süreç sadeliği ve ultra düşük bellek dengesi en yüksek seçenek.

---

## 5. Mimari ve Modüller

Uygulama, paralel geliştirme ve test edilebilirlik için birbirinden net arayüzlerle ayrılmış 6 temel modülden oluşur:

```text
LiteWall.App (Giriş noktası: Tekil Örnek Mutex + ApplicationContext + Tray)
 ├── DesktopHost (Win32)     : Progman/WorkerW yerleştirme, monitör host HWND'leri, Explorer kurtarma
 ├── VideoEngine (libmpv)    : libmpv-2.dll P/Invoke, d3d11va hwdec, loop/mute/pause/panscan
 ├── MonitorManager          : Monitör algılama (DeviceName/Bounds), monitör->oynatıcı yaşam döngüsü
 ├── AutoPauseService        : Monitör bazlı tam ekran/maksimize algılama, ekran kilidi, pil/güç olayları
 ├── LibraryService          : Yerel klasör tarama + Windows IShellItemImageFactory thumbnail üretimi
 ├── ConfigService           : %AppData%\LiteWall\config.json okuma/yazma + HKCU başlangıç kaydı
 └── UI (On-Demand WinForms) : Koyu temalı LibraryForm (kapatılınca Dispose + bellek temizliği)
```

### 5.1. Win32 Masaüstü Katmanı (`DesktopHost`)
* **Çift Uyumlu `WorkerW` Stratejisi:**
  1. `Progman` bulunur ve `SendMessageTimeout(progman, 0x052C, 0xD, 0x1, ...)` gönderilir.
  2. **Klasik Windows 10 / 11 (23H2 ve öncesi):** `SHELLDLL_DefView` içeren `WorkerW`'nin hemen ardındaki kardeş `WorkerW` bulunur ve host pencere buna `SetParent` edilir.
  3. **Windows 11 24H2 / 25H2+ (Build 26300):** `SHELLDLL_DefView` doğrudan `Progman` altında ve `WorkerW` onun kardeşi olabilir (`raised desktop`). Host pencere `Progman` altına yerleştirilip Z-sırasında `SHELLDLL_DefView`'ın hemen arkasına (`SetWindowPos` ile `HWND_BOTTOM` veya `SHELLDLL_DefView` sonrası) ve `WorkerW` katmanıyla uyumlu konumlandırılır; masaüstü ikonları her zaman üstte kalır.
* **Koordinat Dönüşümü:** Her monitörün sanal masaüstü koordinatları (`Bounds.X`, `Bounds.Y`, `Width`, `Height`), `ScreenToClient` ile üst `WorkerW`/`Progman` istemci koordinatlarına çevrilir (negatif koordinatlı sol/üst monitörler dahil).
* **Explorer Yeniden Başlama Kurtarma:** `RegisterWindowMessage("TaskbarCreated")` dinlenir; `explorer.exe` yeniden başlarsa host pencereler otomatik yeniden bağlanır.
* **Temiz Kapanış:** Tüm host pencereler yok edilir ve `SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, null, SPIF_SENDCHANGE)` ile masaüstü tazelenir.

### 5.2. Video Oynatma Motoru (`VideoEngine` — `libmpv`)
* Her aktif video oynatan monitör için ayrı bir `mpv_handle` oluşturulur ve doğrudan ilgili host penceresinin `HWND`'sine (`wid`) bağlanır.
* **Varsayılan `libmpv` performans ayarları:**
  * `hwdec=d3d11va` (başarısız olursa `auto-safe` geri dönüşü)
  * `gpu-api=d3d11`, `vo=gpu`
  * `loop-file=inf` (kesintisiz döngü)
  * `mute=yes` (varsayılan sessiz; kullanıcı açarsa `volume=0..100`)
  * `panscan=1.0` (varsayılan doldur/cover; isteğe bağlı `0.0` sığdır/fit)
  * `no-osc`, `no-osd-bar`, `no-input-default-bindings`, `no-sub` (sıfır OSD/altyazı yükü)
  * `demuxer-max-bytes=16MiB`, `demuxer-max-back-bytes=4MiB` (RAM tavanı)
* Duraklatılan monitörde `pause=yes` ayarlanır; kapatılan monitörde `mpv_terminate_destroy` ile native kaynaklar anında serbest bırakılır.

### 5.3. Çoklu Monitör Yönetimi (`MonitorManager`)
* Her monitör Windows aygıt adıyla (`\\.\DISPLAY1`, `\\.\DISPLAY2` vb.) ve çözünürlüğüyle eşleştirilir.
* Kullanıcı her monitör için bağımsız olarak:
  * Video seçebilir,
  * Duraklatabilir / devam ettirebilir,
  * Sesi açıp kapatabilir / seviyesini ayarlayabilir,
  * Monitörü "Kapalı (Normal Duvar Kağıdı)" durumuna alabilir.
* `SystemEvents.DisplaySettingsChanged` olayı ile monitör takma/çıkarma veya çözünürlük değişimi anında senkronize edilir.

### 5.4. Akıllı Duraklatma (`AutoPauseService`)
* **Monitör Bazlı Pencere Algılama:** ~750 ms aralıklı çok hafif bir tarama ile görünür (`IsWindowVisible`), küçültülmemiş (`!IsIconic`), gizlenmemiş (`DWMWA_CLOAKED == 0`), shell/görev çubuğu/LiteWall dışındaki üst düzey pencereler kontrol edilir. Bir pencere ilgili monitör alanını tamamen kaplıyorsa (tam ekran oyun/video veya maksimize pencere) **yalnızca o monitördeki** video duraklatılır; pencere küçülünce/kapanınca devam eder.
* **Sistem Olayları (Olay tabanlı — sıfır polling):**
  * Ekran kilitlendiğinde (`SessionLock`) → tüm monitörler duraklatılır; açılınca (`SessionUnlock`) devam eder.
  * Monitör kapandığında / uyku modunda (`WM_POWERBROADCAST`) → tüm monitörler duraklatılır.
  * Pil modunda (`PowerLineStatus.Offline`) → ayar açıksa (varsayılan: açık) tüm monitörler duraklatılır.
* Kullanıcının elle duraklattığı bir monitör, otomatik devam tetiklendiğinde kendi kendine açılmaz (manuel öncelik).

### 5.5. Yerel Kütüphane ve Küçük Resimler (`LibraryService`)
* Kullanıcının seçtiği yerel klasördeki desteklenen video dosyaları listelenir (öncelik `.mp4`; ayrıca `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, `.m4v`).
* Küçük resimler (`240x135`, 16:9) yalnızca Kütüphane Penceresi açıldığında, arka plan thread'inde Windows Shell `IShellItemImageFactory` aracılığıyla çekilir (FFmpeg, `libmpv` bağlantısı veya ek disk önbelleği yok).
* Windows Shell'in yerel olarak küçük resim üretemediği dosyalarda temiz bir yer tutucu video ikonu gösterilir; oynatma tarafında ise `libmpv` tüm formatları açmaya devam eder.
* Kütüphane penceresi kapatıldığında tüm `Bitmap` nesneleri `Dispose()` edilir; RAM'de önizleme tutulmaz.

### 5.6. Sistem Tepsisi ve İsteğe Bağlı Kütüphane Arayüzü (`UI`)
* **Başlangıç:** Penceresiz başlar, yalnızca sistem tepsisi ikonu oluşturur ve kayıtlı monitör duvar kağıtlarını hemen başlatır.
* **Tepsi Menüsü:** Kütüphaneyi Aç, Tümünü Duraklat / Devam Ettir, Akıllı Duraklatma (Açık/Kapalı), Windows ile Başlat (Açık/Kapalı), Çıkış.
* **Kütüphane Penceresi (Koyu Tema WinForms):**
  * Üstte bağlı monitörlerin sekmeleri (`Monitör 1 — 1920x1080`, `Monitör 2 — 2560x1440`...)
  * Klasör seçici + Yenile butonu
  * Video kartları ızgarası (küçük resim + dosya adı; aktif video vurgulu)
  * Alt kontrol çubuğu: Duraklat/Oynat, Ses (Kapalı/Açık + seviye), Ölçekleme (Doldur / Sığdır), Bu Monitörü Kapat
  * Kapat (`X`) butonuna basıldığında pencere gizlenmez — **`Dispose()` ile bellekten tamamen silinir**.

### 5.7. Yapılandırma ve Tekil Örnek (`ConfigService`)
* Dosya yolu: `%AppData%\LiteWall\config.json` (atomik yazma: geçici dosyaya yaz + değiştir).
* Tekil örnek (Single Instance): Adlandırılmış `Mutex` ile ikinci kez açılırsa mevcut örneğe Kütüphane Penceresini açması için sinyal gönderir ve kapanır.

---

## 6. Kararların Özeti

* **Kullanıcı kararları:** C# (.NET 8), yalnızca yerel video kütüphanesi (öncelik MP4), ultra düşük RAM/CPU önceliği, her monitör bağımsız kontrol, Sistem Tepsisi + isteğe bağlı açılıp bellekten silinen Kütüphane Penceresi, Yaklaşım 1 (Tek Süreç Win32/WinForms + `libmpv`), küçük resimlerde saf Windows Shell önbelleği + desteklenmeyenlerde yer tutucu ikon (ek disk önbelleği yok).
* **Önerilen ve dahil edilen varsayılanlar:** Monitör bazlı akıllı duraklatma (tam ekran/maksimize, ekran kilidi, monitör kapalı, pil modu), varsayılan sessiz (isteğe bağlı ses), Windows ile başlama seçeneği, temiz duvar kağıdı tazeleme.
* **Geliştiriciye bırakılanlar:** İç sınıf/dosya isimlendirmeleri, WinForms koyu tema renk paleti ve kart boyut ince ayarları, `libmpv-2.dll` indirme/paketleme betiği ayrıntıları, birim/entegrasyon testi yapısı.
