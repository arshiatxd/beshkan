<div align="center" dir="rtl">

<img src="assets/app_logo.png" alt="لوگوی بشکن" width="128" />

# بشکن | Beshkan

**کلاینت سبک، متن‌باز و بدون فیلترشکن برای عبور همزمان دیسکورد، بازی‌ها، شبکه‌های اجتماعی و APIها در ایران**

[![Version](https://img.shields.io/badge/version-0.1.1-0054E3?style=flat-square)](https://github.com/arshiatxd/beshkan/releases/tag/v0.1.1)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-blue?style=flat-square)](https://github.com/arshiatxd/beshkan)
[![Runtime](https://img.shields.io/badge/.NET-10%20Desktop-512BD4?style=flat-square)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![License](https://img.shields.io/badge/license-MIT-green?style=flat-square)](LICENSE)

[دانلود نسخه 0.1.1](https://github.com/arshiatxd/beshkan/releases/tag/v0.1.1) · [راهنمای اپراتورها](docs/ISP_GUIDE.md) · [افزودن برنامه دلخواه](docs/CUSTOM_APP_GUIDE.md) · [حریم خصوصی](PRIVACY.md) · [گزارش مشکل](https://github.com/arshiatxd/beshkan/issues)

</div>

---

<div dir="rtl">

## معرفی

**بشکن (Beshkan)** یک ابزار دسکتاپ ویندوزی مبتنی بر **`.NET 10`** است که بدون نیاز به VPN خارجی یا تغییر DNS سیستم‌عامل، ترافیک انتخابی شما (دیسکورد، بازی‌ها، شبکه‌های اجتماعی و سرویس‌های AI/API) را از محدودیت‌های شبکه عبور می‌دهد. سایر ترافیک اینترنت شما کاملاً **مستقیم و بدون کاهش سرعت** باقی می‌ماند.

بشکن بر پایه تجربیات و ارتقاهای فنی **Discord Shield** ساخته و برای استفاده همزمان روی چندین سرویس و اپراتور مختلف ایران گسترش داده شده است.

## ویژگی‌های کلیدی (نسخه 0.1.1)

- **انتخاب همزمان واقعی (Multi-Selection):** اتصال همزمان به **Discord** + **چندین بازی/لانچر** + **چندین شبکه اجتماعی و API** با قابلیت جستجو، انتخاب همه و لغو همه در صفحه اصلی و تب‌های مجزا.
- **۱۰ استراتژی هوشمند ویژه اپراتورهای ایران:** شامل استراتژی‌های اختصاصی **Shatel / TCI** (با SNI ابرآروان و رفع افت `-L 1`)، **MCI / Irancell / Rightel**، **Domestic SNI**، **Native Split**، حالت **پروکسی خالص (بدون درایور)**، **Adaptive Disorder**، **Direct Safe Mode** و **Adaptive ISP DNS**.
- **استقلال کامل از DNS کارت شبکه:** تشخیص خودکار DNS مسموم اپراتور و هدایت موقت روی پورت‌های غیر ۵۳ (`208.67.220.220:443`، `208.67.222.222:443`، `77.88.8.8:1253`، `77.88.8.1:1253`، `208.67.222.222:5353`، `94.140.14.14:5353`) همراه با ۸ سرور DoH بدون دستکاری تنظیمات ویندوز.
- **پشتیبانی از Discord Phoenix و محافظت صوتی UDP:** پشتیبانی کامل از پوشه‌های `phoenix-*` و `app-*` در نسخه‌های Stable، PTB، Canary و Development به‌همراه `UdpDesyncService` (IPv4 + IPv6، پورت `3479`، STUN/DTLS/Discovery با TTL متغیر و ریدایرکت DNS لایه صوتی).
- **مسدودسازی IPهای جعلی و رله چندمسیره:** رد خودکار IPهای مسدودکننده اپراتورها (`10.10.34.34-36`، `195.175.254.2/3`، `2a01:358:4014:a00::3`)، failover خودکار بین چند IP سالم، و PAC بدون تنزل به SOCKS4 (`PROXY; SOCKS5; DIRECT`).
- **افزودن بسیار ساده برنامه و بازی دلخواه:**
  - Drag & Drop فایل `.exe`، میانبر `.lnk`/`.url` یا **پوشه کامل** برنامه.
  - انتخاب از برنامه‌های در حال اجرا با نشانگر **«• آنلاین»** برای برنامه‌های دارای ارتباط شبکه فعال.
  - تشخیص هوشمند با تایپ **نام برنامه یا لینک سایت** (مثلاً `chatgpt` یا `https://api.example.com`).
  - تحلیل خودکار SDKها (`Steamworks`, `EOS`, `EasyAntiCheat`, `BattlEye`, `PlayFab`, `Photon`, `Vivox`, `GOG`) و فایل‌های پیکربندی (`.json`, `.ini`, `.cfg`, `.yaml`, `.toml`, `.env` و پوشه `resources` برنامه‌های Electron).
- **به‌روزرسان خودکار داخل برنامه (Temp Updater):** بررسی خودکار آخرین نسخه در GitHub Releases و نمایش پنجره اعلان نصب (Overlay Notification)، دانلود در پوشه موقت سیستم (`%TEMP%\BeshkanUpdate`) و پاک‌سازی کامل پس از نصب یا لغو بدون اشغال فضای اضافی.
- **پشتیبانی از زبان فارسی/انگلیسی و اندازه فونت:** جابه‌جایی آنی بین **فارسی (RTL)** و **English (LTR)** بدون نیاز به ری‌استارت، به‌همراه تنظیم اندازه فونت (`کوچک` / `عادی` / `بزرگ` / `خیلی بزرگ`).
- **بدون Telemetry و بدون Bloatware:** تمام پردازش‌ها محلی است و هنگام نصب، انتخاب‌ها و تنظیمات کاملاً خالی و تمیز آغاز می‌شوند.
- **طراحی کلاسیک XP و راست‌به‌چپ فارسی:** پشتیبانی از تم روشن، تاریک، سفارشی با چرخه رنگ RGB و تغییر رنگ دست بشکن به‌همراه Tray Icon و انیمیشن/صدای بشکن.

## سرویس‌ها، بازی‌ها و APIهای آماده

### شبکه‌های اجتماعی و APIها (۱۹ پروفایل آماده)
- **پیام‌رسان و شبکه اجتماعی:** `Telegram` (وب، DCها و تنظیم سریع پروکسی دسکتاپ روی `1080`)، `WhatsApp`، `Instagram`، `X / Twitter`، `Threads`، `Reddit`، `Facebook / Messenger`، `Pinterest`، `TikTok`، `TeamSpeak`
- **رسانه و استریم:** `YouTube`، `Spotify` (پخش + تمام CDNهای کاور آلبوم و هنرمند)، `Twitch`، `Kick`، `SoundCloud`
- **هوش مصنوعی و ابزارهای برنامه‌نویسی (API):** `ChatGPT / OpenAI`، `Google Gemini / AI Studio`، `Claude / Anthropic`، `GitHub / Copilot / Dev APIs` (شامل `Cursor`، `Hugging Face`، `Docker Hub`، `npm` و `PyPI`)

### بازی‌ها و لانچرها (۲۷ پروفایل آماده)
`Steam`، `Counter-Strike 2`، `Dota 2`، `Valorant / Riot Vanguard`، `League of Legends`، `Epic Games / Fortnite`، `Rocket League`، `PUBG: BATTLEGROUNDS`، `Battle.net / Call of Duty`، `Overwatch 2`، `EA App / Apex Legends`، `Minecraft`، `CurseForge / Modrinth`، `Roblox`، `Ubisoft Connect`، `Rainbow Six Siege`، `Rockstar Games Launcher / GTA V`، `FiveM / RedM`، `Genshin Impact / HoYoverse`، `Honkai: Star Rail`، `Wuthering Waves`، `Warframe`، `Dead by Daylight`، `Path of Exile 1 & 2`، `FACEIT`، `GOG Galaxy`، `Xbox / Game Pass PC`

## پیش‌نیازها و نصب

1. [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) را نصب کنید.
2. فایل **`BeshkanSetup.exe`** را از بخش [Releases](https://github.com/arshiatxd/beshkan/releases/tag/v0.1.1) دانلود و اجرا کنید.
3. برای عملکرد کامل فیلتر بسته‌ها (WinDivert)، برنامه را با دسترسی **Administrator** اجرا نمایید (حالت پروکسی خالص حتی بدون درایور نیز فعال است).

### اطلاعات فایل‌های نسخه `0.1.1`
- **نصاب ویندوز (`BeshkanSetup.exe`):**
  - حجم: `3,446,180` بایت (~3.29 MB)
  - SHA-256: `4ACD42748DFFC1678FD627417E36CF69B8AAEE850A415421A30238CF758A6094`
- **نسخه قابل حمل (`Beshkan-v0.1.1-win-x64.zip`):**
  - حجم: `1,750,166` بایت (~1.67 MB)
  - SHA-256: `22FB3CA90BC7A1FDA81F9E334B6C6AA8B3E9E08172CF84B41021AACC6421A880`

## ساخت از سورس (Build from Source)

```bat
git clone https://github.com/arshiatxd/beshkan.git
cd beshkan
build.bat
```

یا با خط فرمان `.NET`:

```powershell
dotnet build src\Beshkan.csproj -c Release --no-incremental
```

## ساختار پوشه پروژه

```text
beshkan/
├── assets/                   لوگوی برنامه
├── docs/                     راهنمای اپراتورها و افزودن برنامه دلخواه
├── .github/                  قالب‌های Issue و Workflow بیلد
├── releases/                 محل خروجی نصاب BeshkanSetup.exe
├── src/                      سورس کامل کلاینت WPF (.NET 10)
├── build.bat                 اسکریپت ساخت خودکار Release و نصاب
├── LICENSE                   مجوز MIT
├── CONTRIBUTING.md           راهنمای مشارکت
├── PRIVACY.md                سیاست حریم خصوصی
├── SECURITY.md               سیاست امنیت و گزارش آسیب‌پذیری
└── README.md                 مستندات فارسی پروژه
```

## مجوز و سازنده

توسعه‌یافته با ❤️ توسط **[arshiatxd](https://github.com/arshiatxd)** تحت مجوز [MIT](LICENSE).

</div>
