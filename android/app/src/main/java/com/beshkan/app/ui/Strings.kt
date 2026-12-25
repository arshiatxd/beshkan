package com.beshkan.app.ui

class BeshkanStrings(val isEn: Boolean) {
    private fun t(fa: String, en: String): String = if (isEn) en else fa

    val appName get() = t("بشکن", "Beshkan")
    val navConnect get() = t("اتصال", "Connect")
    val navGames get() = t("بازی‌ها", "Games")
    val navSocial get() = t("اجتماعی", "Social")
    val navSettings get() = t("تنظیمات", "Settings")

    val ready get() = t("آماده اتصال", "Ready to connect")
    val readySub get() = t("ترافیک مستقیم است • بدون VPN", "Traffic is direct • No VPN")
    val connecting get() = t("در حال اتصال...", "Connecting...")
    val connected get() = t("متصل", "Connected")
    val connectedSub get() = t("عبور مستقیم DPI فعال • بدون VPN", "Direct DPI bypass active • No VPN")
    val failed get() = t("اتصال ناموفق", "Connection failed")
    val pingLabel get() = t("پینگ:", "Ping:")
    val strategyLabel get() = t("استراتژی:", "Strategy:")
    val suggestedLabel get() = t("پیشنهادی:", "Suggested:")
    val discord get() = t("دیسکورد", "Discord")
    val games get() = t("بازی‌ها", "Games")
    val socialApi get() = t("شبکه اجتماعی و API", "Social & API")
    val noneSelected get() = t("انتخاب نشده", "None selected")
    val cancel get() = t("لغو", "Cancel")
    val done get() = t("تایید", "Done")
    val close get() = t("بستن", "Close")
    val save get() = t("ذخیره", "Save")
    val delete get() = t("حذف", "Delete")
    val edit get() = t("ویرایش", "Edit")
    val installed get() = t("نصب‌شده", "Installed")
    val custom get() = t("سفارشی", "Custom")

    val searchGames get() = t("جستجوی بازی...", "Search games...")
    val searchSocial get() = t("جستجوی برنامه یا API...", "Search apps & APIs...")
    val smartScan get() = t("اسکن هوشمند", "Smart Scan")
    val scanApps get() = t("اسکن برنامه‌ها", "Scan Apps")
    val selectAll get() = t("انتخاب همه", "Select All")
    val clearAll get() = t("لغو همه", "Clear All")
    val addGame get() = t("+ افزودن بازی", "+ Add Game")
    val addApp get() = t("+ افزودن برنامه", "+ Add App")
    val pickInstalled get() = t("انتخاب از برنامه‌های گوشی", "Installed apps on device")
    val addByDomain get() = t("نام / آدرس سایت", "App name / URL")
    val smartDetect get() = t("تشخیص هوشمند", "Smart Detect")
    val searchInstalled get() = t("جستجوی اپ‌های نصب‌شده...", "Search installed apps...")
    val appNameHint get() = t("نام برنامه یا بازی", "App or game name")
    val domainsHint get() = t("دامنه‌ها (هر خط یا با کاما)", "Domains (optional, newline or comma)")
    val addModalEmpty get() = t("موردی یافت نشد", "No matches found")

    val themeSection get() = t("پوسته و تم‌های آماده", "Theme & Presets")
    val lightMode get() = t("لایت", "Light")
    val darkMode get() = t("دارک", "Dark")
    val customMode get() = t("دلخواه", "Custom")
    val resetTheme get() = t("پیش‌فرض", "Reset")
    val paletteSection get() = t("رنگ‌های پوسته و دست", "Palette & Hand Color")
    val chipTitleBar get() = t("نوار عنوان", "Title Bar")
    val chipMainBg get() = t("پس‌زمینه", "Background")
    val chipSidebar get() = t("نوار پایین", "Bottom Bar")
    val chipSurface get() = t("کارت‌ها", "Cards")
    val chipAccent get() = t("رنگ تاکیدی", "Accent")
    val chipHand get() = t("رنگ دست", "Hand Color")

    val langFontSection get() = t("زبان و تنظیمات فونت", "Language & Typography")
    val languageLabel get() = t("زبان:", "Language:")
    val fontFamilyLabel get() = t("نوع فونت:", "Font family:")
    val fontAuto get() = t("خودکار (پیش‌فرض)", "Auto (Default)")
    val fontLalezar get() = t("Lalezar (اصلی)", "Lalezar (Beshkan)")
    val fontSans get() = t("Sans-Serif", "Sans-Serif")
    val fontSerif get() = t("Serif", "Serif")
    val fontMono get() = t("Monospace", "Monospace")
    val fontSizeLabel get() = t("اندازه:", "Size:")
    val fontSmall get() = t("کوچک", "Small")
    val fontNormal get() = t("عادی", "Normal")
    val fontLarge get() = t("بزرگ", "Large")
    val fontXl get() = t("خیلی بزرگ", "XL")
    val customScale get() = t("مقیاس دلخواه:", "Custom scale:")
    val resetFont get() = t("بازنشانی فونت", "Reset Font")
    val fontPreview get() = t(
        "پیش‌نمایش فونت: بشکن — اتصال سریع، سبک و بدون VPN (123)",
        "Font preview: Beshkan — fast, lightweight DPI bypass (123)"
    )

    val networkSection get() = t("شبکه و مسیریابی (ISP)", "Network & Routing (ISP)")
    val netAuto get() = t("خودکار (سیم‌کارت / Wi-Fi)", "Auto (Cellular / Wi-Fi)")
    val netCellular get() = t("اینترنت سیم‌کارت", "Cellular ISP")
    val netWifi get() = t("اینترنت خانگی / Wi-Fi", "Home / Wi-Fi")
    val includeBrowsers get() = t("شامل مرورگرهای نصب‌شده", "Include installed browsers")
    val allAppsMode get() = t("عبور همه برنامه‌های گوشی", "Route all device apps")
    val soundEnabled get() = t("پخش صدای بشکن هنگام اتصال", "Play snap sound on connect")

    val syncSection get() = t("همگام‌سازی با نسخه دسکتاپ", "Sync with Desktop")
    val syncBtn get() = t("QR Code / انتقال تنظیمات", "QR Code / Profile Sync")
    val syncExport get() = t("خروجی (نمایش QR)", "Export (Show QR)")
    val syncImport get() = t("ورودی (اسکن / کد)", "Import (Scan / Code)")
    val copyCode get() = t("کپی کد", "Copy Code")
    val exportJson get() = t("ذخیره JSON", "Save JSON")
    val scanCamera get() = t("اسکن با دوربین", "Scan with Camera")
    val pickQrImage get() = t("انتخاب تصویر QR", "Pick QR Image")
    val importJson get() = t("فایل JSON", "Import JSON")
    val pasteCodeHint get() = t("کد BSK1:... یا JSON را وارد کنید", "Paste BSK1:... or JSON here")
    val applyCode get() = t("اعمال تنظیمات", "Apply Settings")
    val syncApplied get() = t("تنظیمات با موفقیت اعمال شد!", "Settings applied successfully!")
    val syncInvalid get() = t("کد یا فایل نامعتبر است", "Invalid sync code or file")
    val syncCopied get() = t("کد همگام‌سازی کپی شد", "Sync code copied")
    val cameraDenied get() = t("دسترسی دوربین داده نشد", "Camera permission denied")
    val stopCamera get() = t("توقف دوربین", "Stop Camera")

    val privacyBtn get() = t("امنیت و حریم خصوصی", "Privacy & Security")
    val diagnosticsBtn get() = t("کپی گزارش تشخیصی", "Copy Diagnostics")
    val diagnosticsCopied get() = t("گزارش تشخیصی کپی شد", "Diagnostics copied")
    val checkUpdateBtn get() = t("بررسی آپدیت", "Check Updates")
    val upToDate get() = t("به‌روز هستید", "You are up to date")
    val updateAvailable get() = t("نسخه جدید آماده است", "Update available")
    val installUpdate get() = t("نصب آپدیت", "Install Update")
    val later get() = t("بعداً", "Later")
    val privacyTitle get() = t("امنیت و شفافیت فنی بشکن", "Privacy & Technical Transparency")
    val privacyBullets get() = if (isEn) listOf(
        "• Zero Telemetry: No analytics or personal data is ever collected or sent.",
        "• Local VpnService: Traffic is processed only on your phone — zero external VPN servers.",
        "• Smart Split-Tunnel: Only Discord, browsers (optional), and your selected apps enter the tunnel; Iranian banking and local apps stay direct.",
        "• Offline QR Sync: Desktop-to-Android transfer uses compressed local QR/JSON with zero cloud storage."
    ) else listOf(
        "• عدم ثبت گزارش (Zero Telemetry): هیچ آماری از فعالیت شما جمع‌آوری یا ارسال نمی‌شود.",
        "• VpnService محلی: تمام پردازش‌ها روی خود گوشی انجام می‌شود و هیچ سرور واسطی وجود ندارد.",
        "• تفکیک هوشمند برنامه‌ها: فقط دیسکورد، مرورگرها (اختیاری) و برنامه‌های انتخابی از تونل عبور می‌کنند؛ اپ‌های بانکی و ایرانی کاملاً مستقیم‌اند.",
        "• همگام‌سازی آفلاین: انتقال تنظیمات بین ویندوز و اندروید فقط با QR/JSON محلی و بدون سرور ابری انجام می‌شود."
    )
    val gotIt get() = t("متوجه شدم", "Got it")
    val gamesFound get() = t("بازی یافت شد", "games found")
    val appsFound get() = t("برنامه یافت شد", "apps found")
    val vpnDenied get() = t("مجوز VPN تایید نشد", "VPN permission denied")
    val networkCellularShort get() = t("سیم‌کارت", "Cellular")
    val networkWifiShort get() = t("خانگی / Wi-Fi", "Wi-Fi")
}
