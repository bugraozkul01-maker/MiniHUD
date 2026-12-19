using System;
using System.Collections.Generic;
using System.Globalization;

static class L {
    // 0 = Auto (OS language), 1 = English, 2 = Türkçe, 3 = Русский
    public static int Mode { get; private set; }
    public static string Code { get; private set; }

    static readonly Dictionary<string, string> en = new Dictionary<string, string>(StringComparer.Ordinal) {
        // Global / Entry / Tray
        { "already_open", "MiniHUD is already running. Press Ctrl + Alt + M to open Settings." },
        { "tray_settings", "Settings (Ctrl+Alt+M)" },
        { "tray_toggle", "Show / Hide (Ctrl+Alt+H)" },
        { "tray_corner", "Switch Corner (Ctrl+Alt+K)" },
        { "tray_layout", "Horizontal / Vertical (Ctrl+Alt+V)" },
        { "tray_exit", "Exit (Ctrl+Alt+Q)" },
        { "auto_save_on", "Auto-save enabled" },
        { "save_failed", "Could not save settings" },
        { "gpu_not_found", "Windows • No GPU found" },

        // Top Bar & Tabs
        { "btn_test", "Test" },
        { "btn_stop", "Stop" },
        { "tab_metrics", "Metrics" },
        { "tab_extras", "Extras" },
        { "tab_perf", "Performance" },
        { "tab_visual", "Appearance" },
        { "tab_sensors", "Sensors" },

        // Hamburger Menu & Profiles & Themes & Languages
        { "menu_prof_std", "Profile • Standard" },
        { "menu_prof_min", "Profile • Minimal" },
        { "menu_prof_vert", "Profile • Vertical" },
        { "menu_toggle", "Show / Hide HUD" },
        { "menu_exit", "Exit MiniHUD" },
        { "prof_std", "Standard" },
        { "prof_min", "Minimal" },
        { "prof_vert", "Vertical" },
        { "theme_light", "Light" },
        { "theme_dark", "Dark" },
        { "theme_system", "System" },
        { "lang_system", "System" },
        { "lang_en", "English" },
        { "lang_tr", "Türkçe" },
        { "lang_ru", "Русский" },

        // Section Heads
        { "head_gpu", "GPU" },
        { "head_cpu", "CPU" },
        { "head_mem", "Memory" },
        { "head_profile", "Profile" },
        { "head_theme", "App Theme" },
        { "head_lang", "Language" },
        { "head_hotkeys", "Shortcuts" },
        { "head_frames", "Frame Metrics" },
        { "head_gl_test", "OpenGL Test" },
        { "head_auto_fps", "Automatic Frame Detection" },
        { "head_layout", "HUD Layout" },
        { "head_colors", "Colors & Order" },
        { "head_hardware", "Hardware" },
        { "head_live", "Live Telemetry" },
        { "head_conf", "MangoHud Profile" },

        // Metric Labels (14)
        { "lbl_0", "GPU Load" }, { "lbl_1", "GPU Temp" }, { "lbl_2", "GPU Power" }, { "lbl_3", "GPU Clock" }, { "lbl_4", "VRAM" },
        { "lbl_5", "CPU Load" }, { "lbl_6", "CPU Temp" }, { "lbl_7", "CPU Power" }, { "lbl_8", "Avg Clock" }, { "lbl_9", "System RAM" },
        { "lbl_10", "FPS" }, { "lbl_11", "Frametime" }, { "lbl_12", "1% Low" }, { "lbl_13", "Graph" },

        // Metric Hints & Extra Options
        { "hint_gpu_load", "Graphics processor load" },
        { "hint_gpu_temp", "Core temperature" },
        { "hint_vram", "Dedicated memory" },
        { "hint_gpu_clock", "Core frequency" },
        { "hint_gpu_power", "Board power draw" },
        { "opt_vram_clock", "Memory Clock" }, { "desc_vram_clock", "VRAM frequency" },
        { "opt_vram_temp", "Memory Temp" }, { "desc_vram_temp", "VRAM sensor" },
        { "opt_fan_rpm", "Fan RPM" }, { "desc_fan_rpm", "Revolutions per min" },
        { "opt_gpu_model", "GPU Model" }, { "desc_gpu_model", "Full adapter name" },
        { "opt_voltage", "Voltage" }, { "desc_voltage", "Graphics core" },
        { "opt_gpu_color_load", "Colored GPU Load" }, { "desc_load_scale", "White • Yellow • Red" },
        { "opt_fan_pct", "Fan Speed" }, { "desc_fan_pct", "PWM percentage" },

        { "hint_cpu_load", "Total processor load" },
        { "hint_cpu_temp", "Package temperature" },
        { "hint_cpu_power", "Package power draw" },
        { "hint_cpu_clock", "Core average" },
        { "opt_cpu_color_load", "Colored CPU Load" },
        { "opt_peak_clock", "Peak Clock" }, { "desc_peak_clock", "Logical processors" },
        { "opt_threads", "Threads" }, { "desc_threads", "Logical CPU count" },
        { "opt_fahrenheit", "Fahrenheit" }, { "desc_fahrenheit", "Temperature unit" },

        { "hint_ram", "Used physical RAM" },
        { "opt_free_ram", "Free RAM" }, { "desc_free_ram", "Available memory" },
        { "opt_ram_pct", "RAM Usage %" }, { "desc_ram_pct", "Percent used" },
        { "opt_clock", "Clock" }, { "desc_clock", "Local time" },

        // Extras Tab
        { "hk_h", "H   •   Show / Hide" },
        { "hk_v", "V   •   Horizontal / Vertical" },
        { "hk_k", "K   •   Position" },
        { "hk_m", "M   •   Settings" },
        { "hk_q", "Q   •   Quit" },
        { "btn_hide_hud", "Hide HUD" },
        { "btn_show_hud", "Show HUD" },
        { "btn_quit", "Quit MiniHUD" },

        // Performance Tab
        { "hint_fps", "Frames per second" },
        { "hint_ft", "Milliseconds" },
        { "hint_low1", "Slowest 1%" },
        { "hint_graph", "Frametime curve" },
        { "opt_low01", "0.1% Low" }, { "desc_low01", "Last 1,000 frames" },
        { "opt_frame_cnt", "Frame Count" }, { "desc_frame_cnt", "Active game" },
        { "opt_histogram", "Histogram" }, { "desc_histogram", "Bar graph style" },
        { "opt_color_fps", "Colored FPS" },
        { "fps_thresh_lbl", "FPS color thresholds" },
        { "fps_thresh_reset", "↺ 30 / 60" },
        { "cpu_sensor_none", "No temp/watt source (HWiNFO64 / LHM / PawnIO)" },
        { "row_display", "Display" },
        { "btn_cube_start", "Start Test Cube" },
        { "btn_cube_stop", "Stop Test" },
        { "cube_hint", "Measures cube frametimes directly without affecting in-game HUD." },
        { "slider_period", "Sampling period (ms)" },
        { "btn_refresh_stream", "Restart Stream" },
        { "btn_grant_etw", "Grant ETW Access" },
        { "btn_run_admin", "Run as Admin" },
        { "btn_admin_active", "Admin Mode Active" },

        // Appearance Tab
        { "opt_horizontal", "Horizontal HUD" }, { "desc_horizontal", "Arrange groups side by side" },
        { "opt_only_game", "Games Only" }, { "desc_only_game", "Auto-hide on desktop" },
        { "pos_0", "Top Center" }, { "pos_1", "Top Left" }, { "pos_2", "Top Right" },
        { "pos_3", "Bottom Center" }, { "pos_4", "Bottom Left" }, { "pos_5", "Bottom Right" },
        { "slider_font", "Font size (px)" },
        { "slider_alpha", "Opacity (%)" },
        { "slider_gap", "Group spacing (px)" },
        { "btn_reset_val", "↺  Default ({0})" },
        { "btn_reset_colors", "↺  Reset Colors" },
        { "btn_reset_order", "↺  Reset Order" },
        { "btn_first_metric", "Set first metric   ▾" },
        { "color_title", "{0} Color" },
        { "btn_cancel", "Cancel" },
        { "btn_apply", "Apply" },

        // Sensors Tab
        { "btn_scan_sys", "Scan System" },
        { "row_gpu", "GPU" }, { "row_vram", "VRAM" }, { "row_cpu", "CPU" }, { "row_ram", "System Memory" }, { "row_game", "Game" },
        { "btn_import", "Import Settings" },
        { "btn_export", "Export Settings" },
        { "conf_note", "Only supported .conf options are imported/exported." },
        { "file_too_large", "File is too large." },

        // Frame / ETW / DXGI Statuses
        { "st_waiting_frames", "Waiting for frames" },
        { "st_measuring", "Measuring" },
        { "st_etw_ready", "Waiting for game (ETW ready)   •   Desktop & browsers ignored" },
        { "st_dxgi_ready", "Waiting for fullscreen game (DXGI fallback)" },
        { "st_dxgi_etw_hint", "   •   Grant ETW for unlimited FPS" },
        { "st_etw_blocked", "ETW access denied   •   Performance Log Users or Admin required" },
        { "st_src_dxgi", "DXGI screen" },
        { "st_src_etw", "ETW game" },
        { "st_dxgi_game", "Fullscreen game (DXGI)" },
        { "st_etw_not_started", "ETW not started" },
        { "st_etw_denied_code", "ETW access denied (Code 5)" },
        { "st_etw_start_err", "ETW session failed (Code {0})" },
        { "st_etw_prov_err", "ETW provider error (DXGI={0}, DxgK={1})" },
        { "st_etw_active", "ETW active • Waiting for game" },
        { "st_etw_consumer_err", "ETW consumer failed (Code {0})" },
        { "st_etw_err", "ETW error: {0}" },
        { "st_csv_no_col", "Frametime column not found" },
        { "st_csv_ready", "CSV monitor ready" },

        // ETW Permission Dialogs
        { "etw_ok_title", "MiniHUD • ETW Access Granted" },
        { "etw_ok_msg", "User ('{0}') was added to Performance Log Users.\n\nPermanent effect applies after signing out and back into Windows.\nRestart MiniHUD as Administrator now to view unlimited ETW FPS immediately?" },
        { "etw_manual_title", "MiniHUD • ETW Access" },
        { "etw_manual_msg", "Open PowerShell as Administrator and run the command copied to your clipboard:\n\n{0}" },

        // Cube Window
        { "cube_title_init", "MiniHUD    /    OpenGL Test     •     Esc to close" },
        { "cube_gl_err", "Could not initialize OpenGL context." },
        { "cube_default_hz", " (default)" },
        { "cube_stats", "{0}   •   Target {1} FPS   •   Measured {2} FPS" }
    };

    static readonly Dictionary<string, string> tr = new Dictionary<string, string>(StringComparer.Ordinal) {
        { "already_open", "MiniHUD zaten açık. Ayarlar için Ctrl + Alt + M tuşlarını kullanın." },
        { "tray_settings", "Ayarlar (Ctrl+Alt+M)" },
        { "tray_toggle", "Göster / Gizle (Ctrl+Alt+H)" },
        { "tray_corner", "Köşe değiştir (Ctrl+Alt+K)" },
        { "tray_layout", "Yatay / Dikey (Ctrl+Alt+V)" },
        { "tray_exit", "Çıkış (Ctrl+Alt+Q)" },
        { "auto_save_on", "Otomatik kayıt açık" },
        { "save_failed", "Ayarlar kaydedilemedi" },
        { "gpu_not_found", "Windows • GPU bulunamadı" },

        { "btn_test", "Test" },
        { "btn_stop", "Durdur" },
        { "tab_metrics", "Ölçümler" },
        { "tab_extras", "Ekstralar" },
        { "tab_perf", "Performans" },
        { "tab_visual", "Görünüm" },
        { "tab_sensors", "Sensörler" },

        { "menu_prof_std", "Profil • Standart" },
        { "menu_prof_min", "Profil • Sade" },
        { "menu_prof_vert", "Profil • Dikey" },
        { "menu_toggle", "HUD göster / gizle" },
        { "menu_exit", "Uygulamayı kapat" },
        { "prof_std", "Standart" },
        { "prof_min", "Sade" },
        { "prof_vert", "Dikey" },
        { "theme_light", "Açık" },
        { "theme_dark", "Koyu" },
        { "theme_system", "Sistem" },
        { "lang_system", "Sistem" },
        { "lang_en", "English" },
        { "lang_tr", "Türkçe" },
        { "lang_ru", "Русский" },

        { "head_gpu", "GPU" },
        { "head_cpu", "CPU" },
        { "head_mem", "Bellek" },
        { "head_profile", "Profil" },
        { "head_theme", "Uygulama teması" },
        { "head_lang", "Dil" },
        { "head_hotkeys", "Kısayollar" },
        { "head_frames", "Kare ölçümleri" },
        { "head_gl_test", "OpenGL testi" },
        { "head_auto_fps", "Otomatik kare algılama" },
        { "head_layout", "HUD yerleşimi" },
        { "head_colors", "Renk ve sıralama" },
        { "head_hardware", "Donanım" },
        { "head_live", "Canlı veriler" },
        { "head_conf", "MangoHud profili" },

        { "lbl_0", "GPU kullanımı" }, { "lbl_1", "GPU sıcaklığı" }, { "lbl_2", "Kart gücü" }, { "lbl_3", "GPU frekansı" }, { "lbl_4", "VRAM" },
        { "lbl_5", "CPU kullanımı" }, { "lbl_6", "CPU sıcaklığı" }, { "lbl_7", "CPU paket gücü" }, { "lbl_8", "Ort. frekans" }, { "lbl_9", "Sistem RAM" },
        { "lbl_10", "FPS" }, { "lbl_11", "Kare süresi" }, { "lbl_12", "%1 düşük" }, { "lbl_13", "Grafik" },

        { "hint_gpu_load", "Grafik işlemci yükü" },
        { "hint_gpu_temp", "Çip sıcaklığı" },
        { "hint_vram", "Ayrılmış bellek" },
        { "hint_gpu_clock", "Çekirdek frekansı" },
        { "hint_gpu_power", "Kart tüketimi" },
        { "opt_vram_clock", "Bellek frekansı" }, { "desc_vram_clock", "VRAM saati" },
        { "opt_vram_temp", "Bellek sıcaklığı" }, { "desc_vram_temp", "VRAM sensörü" },
        { "opt_fan_rpm", "Fan devri" }, { "desc_fan_rpm", "Dakikadaki devir" },
        { "opt_gpu_model", "GPU modeli" }, { "desc_gpu_model", "Kartın tam adı" },
        { "opt_voltage", "Voltaj" }, { "desc_voltage", "Grafik çekirdeği" },
        { "opt_gpu_color_load", "Renkli GPU yükü" }, { "desc_load_scale", "Beyaz • Sarı • Kırmızı" },
        { "opt_fan_pct", "Fan hızı" }, { "desc_fan_pct", "PWM yüzdesi" },

        { "hint_cpu_load", "Toplam işlemci yükü" },
        { "hint_cpu_temp", "Paket sıcaklığı" },
        { "hint_cpu_power", "Paket tüketimi" },
        { "hint_cpu_clock", "Çekirdek ortalaması" },
        { "opt_cpu_color_load", "Renkli CPU yükü" },
        { "opt_peak_clock", "En yüksek frekans" }, { "desc_peak_clock", "Mantıksal işlemciler" },
        { "opt_threads", "İş parçacıkları" }, { "desc_threads", "Mantıksal işlemci sayısı" },
        { "opt_fahrenheit", "Fahrenheit" }, { "desc_fahrenheit", "Sıcaklık birimi" },

        { "hint_ram", "Kullanılan fiziksel RAM" },
        { "opt_free_ram", "Boş RAM" }, { "desc_free_ram", "Kullanılabilir bellek" },
        { "opt_ram_pct", "RAM doluluğu" }, { "desc_ram_pct", "Kullanım yüzdesi" },
        { "opt_clock", "Saat" }, { "desc_clock", "Yerel saat" },

        { "hk_h", "H   •   Göster / gizle" },
        { "hk_v", "V   •   Yatay / dikey" },
        { "hk_k", "K   •   Konum" },
        { "hk_m", "M   •   Ayarlar" },
        { "hk_q", "Q   •   Kapat" },
        { "btn_hide_hud", "HUD’u gizle" },
        { "btn_show_hud", "HUD’u göster" },
        { "btn_quit", "MiniHUD’u kapat" },

        { "hint_fps", "Saniyedeki kare" },
        { "hint_ft", "Milisaniye" },
        { "hint_low1", "En yavaş %1" },
        { "hint_graph", "Kare süresi eğrisi" },
        { "opt_low01", "%0,1 düşük" }, { "desc_low01", "Son 1.000 kare" },
        { "opt_frame_cnt", "Kare sayısı" }, { "desc_frame_cnt", "Aktif oyun" },
        { "opt_histogram", "Histogram" }, { "desc_histogram", "Grafik sütunları" },
        { "opt_color_fps", "Renkli FPS" },
        { "fps_thresh_lbl", "FPS renk eşikleri" },
        { "fps_thresh_reset", "↺ 30 / 60" },
        { "cpu_sensor_none", "Sıcaklık/watt kaynağı yok (HWiNFO64 / LHM / PawnIO)" },
        { "row_display", "Ekran" },
        { "btn_cube_start", "Test küpünü başlat" },
        { "btn_cube_stop", "Testi durdur" },
        { "cube_hint", "Küpün kare süreleri doğrudan ölçülür. Oyundaki HUD etkilenmez." },
        { "slider_period", "Ölçüm yenileme süresi (ms)" },
        { "btn_refresh_stream", "Akışı yenile" },
        { "btn_grant_etw", "ETW iznini ver" },
        { "btn_run_admin", "Yönetici başlat" },
        { "btn_admin_active", "Yönetici modu aktif" },

        { "opt_horizontal", "Yatay HUD" }, { "desc_horizontal", "Grupları yan yana diz" },
        { "opt_only_game", "Sadece oyunlarda" }, { "desc_only_game", "Masaüstünde otomatik gizle" },
        { "pos_0", "Üst orta" }, { "pos_1", "Üst sol" }, { "pos_2", "Üst sağ" },
        { "pos_3", "Alt orta" }, { "pos_4", "Alt sol" }, { "pos_5", "Alt sağ" },
        { "slider_font", "Yazı boyutu (px)" },
        { "slider_alpha", "Opaklık (%)" },
        { "slider_gap", "Grup aralığı (px)" },
        { "btn_reset_val", "↺  Varsayılan ({0})" },
        { "btn_reset_colors", "↺  Renkleri sıfırla" },
        { "btn_reset_order", "↺  Sıralamayı sıfırla" },
        { "btn_first_metric", "İlk ölçümü seç   ▾" },
        { "color_title", "{0} rengi" },
        { "btn_cancel", "İptal" },
        { "btn_apply", "Uygula" },

        { "btn_scan_sys", "Sistemi tara" },
        { "row_gpu", "GPU" }, { "row_vram", "VRAM" }, { "row_cpu", "CPU" }, { "row_ram", "Sistem belleği" }, { "row_game", "Oyun" },
        { "btn_import", "Ayarları içe aktar" },
        { "btn_export", "Ayarları dışa aktar" },
        { "conf_note", "Yalnızca desteklenen .conf seçenekleri aktarılır." },
        { "file_too_large", "Dosya çok büyük." },

        { "st_waiting_frames", "Kare akışı bekleniyor" },
        { "st_measuring", "Ölçülüyor" },
        { "st_etw_ready", "Oyun bekleniyor (ETW hazır)   •   Masaüstü ve tarayıcılar hariç tutulur" },
        { "st_dxgi_ready", "Tam ekran oyun bekleniyor (DXGI yedek)" },
        { "st_dxgi_etw_hint", "   •   Sınırsız FPS için ETW izni ver" },
        { "st_etw_blocked", "ETW izni kapalı   •   Performans Günlüğü izni veya Yönetici gerekir" },
        { "st_src_dxgi", "DXGI ekran" },
        { "st_src_etw", "ETW oyun" },
        { "st_dxgi_game", "Tam ekran oyun (DXGI)" },
        { "st_etw_not_started", "ETW başlatılmadı" },
        { "st_etw_denied_code", "ETW izni kapalı (Kod 5)" },
        { "st_etw_start_err", "ETW oturumu açılamadı (Kod {0})" },
        { "st_etw_prov_err", "ETW sağlayıcı hatası (DXGI={0}, DxgK={1})" },
        { "st_etw_active", "ETW aktif • Oyun bekleniyor" },
        { "st_etw_consumer_err", "ETW tüketici açılamadı (Kod {0})" },
        { "st_etw_err", "ETW hatası: {0}" },
        { "st_csv_no_col", "Kare süresi sütunu bulunamadı" },
        { "st_csv_ready", "CSV izleme hazır" },

        { "etw_ok_title", "MiniHUD • ETW İzni Tamam" },
        { "etw_ok_msg", "Kullanıcı ('{0}') Performans Günlüğü Kullanıcıları grubuna eklendi.\n\nKalıcı etki Windows oturumunu kapatıp açınca devreye girer.\nŞimdi hemen sınırsız ETW FPS görmek için MiniHUD'u Yönetici olarak yeniden başlatalım mı?" },
        { "etw_manual_title", "MiniHUD • ETW İzni" },
        { "etw_manual_msg", "Yönetici PowerShell açıp panoya kopyalanan şu komutu çalıştırın:\n\n{0}" },

        { "cube_title_init", "MiniHUD    /    OpenGL testi     •     Esc ile kapat" },
        { "cube_gl_err", "OpenGL bağlamı açılamadı." },
        { "cube_default_hz", " (varsayılan)" },
        { "cube_stats", "{0}   •   Hedef {1} FPS   •   Ölçülen {2} FPS" }
    };

    static readonly Dictionary<string, string> ru = new Dictionary<string, string>(StringComparer.Ordinal) {
        { "already_open", "MiniHUD уже запущен. Нажмите Ctrl + Alt + M для открытия настроек." },
        { "tray_settings", "Настройки (Ctrl+Alt+M)" },
        { "tray_toggle", "Показать / Скрыть (Ctrl+Alt+H)" },
        { "tray_corner", "Сменить угол (Ctrl+Alt+K)" },
        { "tray_layout", "Гориз. / Верт. (Ctrl+Alt+V)" },
        { "tray_exit", "Выход (Ctrl+Alt+Q)" },
        { "auto_save_on", "Автосохранение включено" },
        { "save_failed", "Не удалось сохранить настройки" },
        { "gpu_not_found", "Windows • GPU не найден" },

        { "btn_test", "Тест" },
        { "btn_stop", "Стоп" },
        { "tab_metrics", "Метрики" },
        { "tab_extras", "Общие" },
        { "tab_perf", "Кадры" },
        { "tab_visual", "Вид" },
        { "tab_sensors", "Сенсоры" },

        { "menu_prof_std", "Профиль • Стандарт" },
        { "menu_prof_min", "Профиль • Минимум" },
        { "menu_prof_vert", "Профиль • Верт." },
        { "menu_toggle", "Показать / скрыть HUD" },
        { "menu_exit", "Закрыть MiniHUD" },
        { "prof_std", "Стандарт" },
        { "prof_min", "Минимум" },
        { "prof_vert", "Вертикальный" },
        { "theme_light", "Светлая" },
        { "theme_dark", "Тёмная" },
        { "theme_system", "Системная" },
        { "lang_system", "Системный" },
        { "lang_en", "English" },
        { "lang_tr", "Türkçe" },
        { "lang_ru", "Русский" },

        { "head_gpu", "GPU" },
        { "head_cpu", "CPU" },
        { "head_mem", "Память" },
        { "head_profile", "Профиль" },
        { "head_theme", "Тема приложения" },
        { "head_lang", "Язык" },
        { "head_hotkeys", "Горячие клавиши" },
        { "head_frames", "Метрики кадров" },
        { "head_gl_test", "Тест OpenGL" },
        { "head_auto_fps", "Автоопределение игры" },
        { "head_layout", "Расположение HUD" },
        { "head_colors", "Цвета и порядок" },
        { "head_hardware", "Оборудование" },
        { "head_live", "Текущие данные" },
        { "head_conf", "Профиль MangoHud" },

        { "lbl_0", "Загрузка GPU" }, { "lbl_1", "Темп. GPU" }, { "lbl_2", "Питание GPU" }, { "lbl_3", "Частота GPU" }, { "lbl_4", "VRAM" },
        { "lbl_5", "Загрузка CPU" }, { "lbl_6", "Темп. CPU" }, { "lbl_7", "Питание CPU" }, { "lbl_8", "Ср. частота" }, { "lbl_9", "ОЗУ" },
        { "lbl_10", "FPS" }, { "lbl_11", "Время кадра" }, { "lbl_12", "1% низкий" }, { "lbl_13", "График" },

        { "hint_gpu_load", "Нагрузка видеокарты" },
        { "hint_gpu_temp", "Температура чипа" },
        { "hint_vram", "Выделенная память" },
        { "hint_gpu_clock", "Частота ядра" },
        { "hint_gpu_power", "Потребление платы" },
        { "opt_vram_clock", "Частота памяти" }, { "desc_vram_clock", "Частота VRAM" },
        { "opt_vram_temp", "Темп. памяти" }, { "desc_vram_temp", "Датчик VRAM" },
        { "opt_fan_rpm", "Обороты кулера" }, { "desc_fan_rpm", "Об/мин" },
        { "opt_gpu_model", "Модель GPU" }, { "desc_gpu_model", "Полное название" },
        { "opt_voltage", "Напряжение" }, { "desc_voltage", "Ядро GPU" },
        { "opt_gpu_color_load", "Цвет нагрузки GPU" }, { "desc_load_scale", "Белый • Жёлтый • Красный" },
        { "opt_fan_pct", "Скорость кулера" }, { "desc_fan_pct", "Процент ШИМ" },

        { "hint_cpu_load", "Общая нагрузка ЦП" },
        { "hint_cpu_temp", "Температура пакета" },
        { "hint_cpu_power", "Потребление пакета" },
        { "hint_cpu_clock", "Средняя по ядрам" },
        { "opt_cpu_color_load", "Цвет нагрузки CPU" },
        { "opt_peak_clock", "Макс. частота" }, { "desc_peak_clock", "Логические ядра" },
        { "opt_threads", "Потоки" }, { "desc_threads", "Число потоков ЦП" },
        { "opt_fahrenheit", "Фаренгейт" }, { "desc_fahrenheit", "Единица температуры" },

        { "hint_ram", "Занятая физ. память" },
        { "opt_free_ram", "Свободно ОЗУ" }, { "desc_free_ram", "Доступная память" },
        { "opt_ram_pct", "Занято ОЗУ %" }, { "desc_ram_pct", "Процент использования" },
        { "opt_clock", "Часы" }, { "desc_clock", "Местное время" },

        { "hk_h", "H   •   Показать / скрыть" },
        { "hk_v", "V   •   Гориз. / верт." },
        { "hk_k", "K   •   Позиция" },
        { "hk_m", "M   •   Настройки" },
        { "hk_q", "Q   •   Выход" },
        { "btn_hide_hud", "Скрыть HUD" },
        { "btn_show_hud", "Показать HUD" },
        { "btn_quit", "Закрыть MiniHUD" },

        { "hint_fps", "Кадров в секунду" },
        { "hint_ft", "Миллисекунды" },
        { "hint_low1", "Худший 1%" },
        { "hint_graph", "Кривая времени кадра" },
        { "opt_low01", "0.1% низкий" }, { "desc_low01", "Посл. 1000 кадров" },
        { "opt_frame_cnt", "Счётчик кадров" }, { "desc_frame_cnt", "Активная игра" },
        { "opt_histogram", "Гистограмма" }, { "desc_histogram", "Столбчатый график" },
        { "opt_color_fps", "Цветной FPS" },
        { "fps_thresh_lbl", "Пороги цвета FPS" },
        { "fps_thresh_reset", "↺ 30 / 60" },
        { "cpu_sensor_none", "Нет источника темп./Вт (HWiNFO64 / LHM / PawnIO)" },
        { "row_display", "Экран" },
        { "btn_cube_start", "Запустить тест-куб" },
        { "btn_cube_stop", "Остановить тест" },
        { "cube_hint", "Измеряет кадры куба напрямую, не мешая HUD в игре." },
        { "slider_period", "Интервал обновления (мс)" },
        { "btn_refresh_stream", "Обновить поток" },
        { "btn_grant_etw", "Выдать права ETW" },
        { "btn_run_admin", "От имени админа" },
        { "btn_admin_active", "Режим админа активен" },

        { "opt_horizontal", "Горизонтальный HUD" }, { "desc_horizontal", "Группы в одну строку" },
        { "opt_only_game", "Только в играх" }, { "desc_only_game", "Скрывать на рабочем столе" },
        { "pos_0", "Сверху по центру" }, { "pos_1", "Сверху слева" }, { "pos_2", "Сверху справа" },
        { "pos_3", "Снизу по центру" }, { "pos_4", "Снизу слева" }, { "pos_5", "Снизу справа" },
        { "slider_font", "Размер шрифта (px)" },
        { "slider_alpha", "Прозрачность (%)" },
        { "slider_gap", "Отступ групп (px)" },
        { "btn_reset_val", "↺  Сброс ({0})" },
        { "btn_reset_colors", "↺  Сброс цветов" },
        { "btn_reset_order", "↺  Сброс порядка" },
        { "btn_first_metric", "Первая метрика   ▾" },
        { "color_title", "Цвет {0}" },
        { "btn_cancel", "Отмена" },
        { "btn_apply", "Применить" },

        { "btn_scan_sys", "Сканировать систему" },
        { "row_gpu", "GPU" }, { "row_vram", "VRAM" }, { "row_cpu", "CPU" }, { "row_ram", "ОЗУ" }, { "row_game", "Игра" },
        { "btn_import", "Импорт настроек" },
        { "btn_export", "Экспорт настроек" },
        { "conf_note", "Поддерживаются только совместимые параметры .conf." },
        { "file_too_large", "Файл слишком большой." },

        { "st_waiting_frames", "Ожидание кадров" },
        { "st_measuring", "Измерение" },
        { "st_etw_ready", "Ожидание игры (ETW готов)   •   Рабочий стол и браузеры исключены" },
        { "st_dxgi_ready", "Ожидание полноэкранной игры (резерв DXGI)" },
        { "st_dxgi_etw_hint", "   •   Выдайте права ETW для точного FPS" },
        { "st_etw_blocked", "Нет прав ETW   •   Нужна группа Performance Log Users или Админ" },
        { "st_src_dxgi", "Экран DXGI" },
        { "st_src_etw", "Игра ETW" },
        { "st_dxgi_game", "Полноэкранная игра (DXGI)" },
        { "st_etw_not_started", "ETW не запущен" },
        { "st_etw_denied_code", "Нет прав ETW (код 5)" },
        { "st_etw_start_err", "Ошибка сессии ETW (код {0})" },
        { "st_etw_prov_err", "Ошибка провайдера ETW (DXGI={0}, DxgK={1})" },
        { "st_etw_active", "ETW активен • Ожидание игры" },
        { "st_etw_consumer_err", "Ошибка потребителя ETW (код {0})" },
        { "st_etw_err", "Ошибка ETW: {0}" },
        { "st_csv_no_col", "Столбец времени кадра не найден" },
        { "st_csv_ready", "CSV-мониторинг готов" },

        { "etw_ok_title", "MiniHUD • Права ETW выданы" },
        { "etw_ok_msg", "Пользователь ('{0}') добавлен в группу «Пользователи журнала производительности».\n\nПостоянный эффект вступит в силу после повторного входа в Windows.\nПерезапустить MiniHUD от имени администратора прямо сейчас?" },
        { "etw_manual_title", "MiniHUD • Права ETW" },
        { "etw_manual_msg", "Откройте PowerShell от имени администратора и выполните команду (скопирована в буфер):\n\n{0}" },

        { "cube_title_init", "MiniHUD    /    Тест OpenGL     •     Esc для выхода" },
        { "cube_gl_err", "Не удалось создать контекст OpenGL." },
        { "cube_default_hz", " (по умолч.)" },
        { "cube_stats", "{0}   •   Цель {1} FPS   •   Измерено {2} FPS" }
    };

    static Dictionary<string, string> active = en;

    static L() {
        Set(0);
    }

    public static void Set(int mode) {
        Mode = Math.Max(0, Math.Min(3, mode));
        string lang = "en";
        if (Mode == 0) {
            try {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                if (iso == "tr") lang = "tr";
                else if (iso == "ru") lang = "ru";
            } catch { }
        } else if (Mode == 2) {
            lang = "tr";
        } else if (Mode == 3) {
            lang = "ru";
        }
        Code = lang;
        active = lang == "tr" ? tr : lang == "ru" ? ru : en;
    }

    public static string T(string key) {
        string val;
        if (active.TryGetValue(key, out val)) return val;
        if (en.TryGetValue(key, out val)) return val;
        return key;
    }

    public static string Fmt(string key, params object[] args) {
        return string.Format(T(key), args);
    }
}
