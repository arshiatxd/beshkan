<div align="center" dir="rtl">

<img src="assets/app_logo.png" alt="لوگوی بشکن" width="128" />

# بشکن | Beshkan

**کلاینت سبک، متن‌باز و بدون فیلترشکن برای عبور همزمان دیسکورد، بازی‌ها، شبکه‌های اجتماعی و APIها در ایران**

[![Version](https://img.shields.io/badge/version-0.2.1-0054E3?style=flat-square)](https://github.com/arshiatxd/beshkan/releases/tag/v0.2.1)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64%20%7C%20Android%2012%2B-blue?style=flat-square)](https://github.com/arshiatxd/beshkan)
[![Runtime](https://img.shields.io/badge/.NET-10%20Desktop-512BD4?style=flat-square)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![License](https://img.shields.io/badge/license-MIT-green?style=flat-square)](LICENSE)

[دانلود نسخه 0.2.1](https://github.com/arshiatxd/beshkan/releases/tag/v0.2.1) · [راهنمای اپراتورها](docs/ISP_GUIDE.md) · [افزودن برنامه دلخواه](docs/CUSTOM_APP_GUIDE.md) · [حریم خصوصی](PRIVACY.md) · [گزارش مشکل](https://github.com/arshiatxd/beshkan/issues)

</div>

---

<div dir="rtl">

## معرفی

**بشکن (Beshkan)** یک ابزار دسکتاپ ویندوزی مبتنی بر **`.NET 10`** است که بدون نیاز به VPN خارجی یا تغییر DNS سیستم‌عامل، ترافیک انتخابی شما (دیسکورد، بازی‌ها، شبکه‌های اجتماعی و سرویس‌های AI/API) را از محدودیت‌های شبکه عبور می‌دهد. سایر ترافیک اینترنت شما کاملاً **مستقیم و بدون کاهش سرعت** باقی می‌ماند.

بشکن بر پایه تجربیات و ارتقاهای فنی **Discord Shield** ساخته و برای استفاده همزمان روی چندین سرویس و اپراتور مختلف ایران گسترش داده شده است.

## ویژگی‌های کلیدی (نسخه 0.2.0)

- **انتخاب همزمان واقعی (Multi-Selection):** اتصال همزمان به **Discord** + **چندین بازی/لانچر** + **چندین شبکه اجتماعی و API** با قابلیت جستجو، انتخاب همه و لغو همه در صفحه اصلی و تب‌های مجزا.
- **موتور یکپارچه Kernel + Proxy برای همه نرم‌افزارهای دسکتاپ و وبسایت‌ها:** سرویس جدید `KernelShieldService` مبتنی بر WinDivert (IPv4 + IPv6) برای تفکیک چندبخشی SNI، Fake TTL داخلی، BadSum و WrongSeq، حذف هدفمند QUIC (UDP/443) و Split-Horizon DNS — حتی برای اپ‌ها و لانچرهایی که PAC سیستم را نادیده می‌گیرند!
- **Split-Horizon Smart DNS (فیلترینگ vs تحریم):** تفکیک هوشمند دامنه‌های فیلترشده داخلی (یوتیوب، دیسکورد، اینستاگرام، تلگرام، واتساپ، روبلاکس، کاور اسپاتیفای) با DNS بدون سانسور و DoH، از دامنه‌های تحریم‌شده خارجی (بازی‌ها، AI، ابزارهای توسعه و احراز هویت اسپاتیفای) با پروب خودکار سریع‌ترین DNS تحریم‌شکن (`Electro`، `Radar Game`، `403.online`، `Shecan`، `Begzar`، `Shelter`، `Shatel DNS`).
- **۱۲ استراتژی هوشمند ویژه اپراتورهای ایران:** پوشش کامل **همراه اول (MCI)**، **ایرانسل (Irancell)**، **رایتل (Rightel)**، **مخابرات (TCI)**، **شاتل (Shatel)**، **آسیاتک (Asiatech)**، **های‌وب (HiWeb)**، **پارس‌آنلاین**، **پیشگامان**، **مبین‌نت (MobinNet)** و **زیتل (Zitel)** همراه با یادآوری آخرین استراتژی موفق (`LastWorkingStrategyName`).
- **استقلال کامل از DNS کارت شبکه:** تشخیص خودکار DNS مسموم اپراتور و هدایت موقت روی پورت‌های غیر ۵۳ (`208.67.220.220:443`، `208.67.222.222:443`، `77.88.8.8:1253`، `77.88.8.1:1253`، `208.67.222.222:5353`، `94.140.14.14:5353`) همراه با ۸ سرور DoH بدون دستکاری تنظیمات ویندوز.
- **پشتیبانی از Discord Phoenix و محافظت صوتی UDP:** پشتیبانی کامل از پوشه‌های `phoenix-*` و `app-*` در نسخه‌های Stable، PTB، Canary و Development به‌همراه `UdpDesyncService` (IPv4 + IPv6، پورت `3479`، STUN/DTLS/Discovery با TTL متغیر و ریدایرکت DNS لایه صوتی).
- **مسدودسازی IPهای جعلی و رله چندمسیره:** رد خودکار IPهای مسدودکننده اپراتورها (`10.10.34.34-36`، `195.175.254.2/3`، `2a01:358:4014:a00::3`)، failover خودکار بین چند IP سالم، و PAC بدون تنزل به SOCKS4 (`PROXY; SOCKS5; DIRECT`).
- **افزودن بسیار ساده برنامه و بازی دلخواه:**
  - Drag & Drop فایل `.exe`، میانبر `.lnk`/`.url` یا **پوشه کامل** برنامه.
  - انتخاب از برنامه‌های در حال اجرا با نشانگر **«• آنلاین»** برای برنامه‌های دارای ارتباط شبکه فعال.
  - تشخیص هوشمند با تایپ **نام برنامه یا لینک سایت** (مثلاً `chatgpt` یا `https://api.example.com`).
  - تحلیل خودکار SDKها (`Steamworks`, `EOS`, `EasyAntiCheat`, `BattlEye`, `PlayFab`, `Photon`, `Vivox`, `GOG`) و فایل‌های پیکربندی (`.json`, `.ini`, `.cfg`, `.yaml`, `.toml`, `.env` و پوشه `resources` برنامه‌های Electron).
- **به‌روزرسان خودکار داخل برنامه (Temp Updater):** بررسی خودکار آخرین نسخه در GitHub Releases و نمایش پنجره اعلان نصب (Overlay Notification)، دانلود در پوشه موقت سیستم (`%TEMP%\BeshkanUpdate`) و پاک‌سازی کامل پس از نصب یا لغو بدون اشغال فضای اضافی.
- **پشتیبانی کامل از فارسی (RTL) و انگلیسی (LTR) به‌همراه شخصی‌سازی کامل فونت:** جابه‌جایی کامل رابط کاربری، جابه‌جایی خودکار **سایدبار و منوی کشویی موبایل** (سمت چپ در انگلیسی، سمت راست در فارسی)، انتخاب **نوع فونت** (خودکار، `Lalezar` یا هر فونت نصب‌شده فارسی/سیستمی با پیش‌نمایش زنده)، تنظیم **اندازه فونت** (حالت‌های آماده + اسلایدر دقیق `80%` تا `135%` و بازنشانی سریع) و منوهای سازگار با تم روشن و تاریک.
- **بدون Telemetry و بدون Bloatware:** تمام پردازش‌ها محلی است و هنگام نصب، انتخاب‌ها و تنظیمات کاملاً خالی و تمیز آغاز می‌شوند.
- **طراحی کلاسیک XP و راست‌به‌چپ فارسی:** پشتیبانی از تم روشن، تاریک، سفارشی با چرخه رنگ RGB و تغییر رنگ دست بشکن به‌همراه Tray Icon و انیمیشن/صدای بشکن.

## سرویس‌ها، بازی‌ها و APIهای آماده

### شبکه‌های اجتماعی و APIها (۱۹ پروفایل آماده)
- **پیام‌رسان و شبکه اجتماعی:** `Telegram` (وب، DCها و تنظیم سریع پروکسی دسکتاپ روی `1080`)، `WhatsApp`، `Instagram`، `X / Twitter`، `Threads`، `Reddit`، `Facebook / Messenger`، `Pinterest`، `TikTok`، `TeamSpeak`
- **رسانه و استریم:** `YouTube`، `Spotify` (پخش + تمام CDNهای کاور آلبوم و هنرمند)، `Twitch`، `Kick`، `SoundCloud`
- **هوش مصنوعی و ابزارهای برنامه‌نویسی (API):** `ChatGPT / OpenAI`، `Google Gemini / AI Studio`، `Claude / Anthropic`، `GitHub / Copilot / Dev APIs` (شامل `Cursor`، `Hugging Face`، `Docker Hub`، `npm` و `PyPI`)

### بازی‌ها و لانچرها (۲۷ پروفایل آماده)
`Steam`، `Counter-Strike 2`، `Dota 2`، `Valorant / Riot Vanguard`، `League of Legends`، `Epic Games / Fortnite`، `Rocket League`، `PUBG: BATTLEGROUNDS`، `Battle.net / Call of Duty`، `Overwatch 2`، `EA App / Apex Legends`، `Minecraft`، `CurseForge / Modrinth`، `Roblox`، `Ubisoft Connect`، `Rainbow Six Siege`، `Rockstar Games Launcher / GTA V`، `FiveM / RedM`، `Genshin Impact / HoYoverse`، `Honkai: Star Rail`، `Wuthering Waves`، `Warframe`، `Dead by Daylight`، `Path of Exile 1 & 2`، `FACEIT`، `GOG Galaxy`، `Xbox / Game Pass PC`

## نسخه اندروید (`v0.2.1` — فوق‌سبک ~2.93 MB)

- **طراحی هماهنگ با ویندوز XP Luna و تمام ۱۰ تم دسکتاپ:** رابط Jetpack Compose مدرن با دکمه بشکن دایره‌ای مرکزی، دو pill وضعیت (`Ping` و `Strategy`)، انتخابگر همزمان دیسکورد/بازی‌ها/اجتماعی و نوار پایین ۴ تبی (بدون نشان زنده سبز روی هدر).
- **تشخیص خودکار اینترنت سیم‌کارت و خانگی (برگرفته از DiscordShield):** سوییچ هوشمند استراتژی‌های `ByeDPI` بومی (`arm64-v8a` / `armeabi-v7a` / `x86_64`) روی همراه اول، ایرانسل، رایتل، شاتل، مخابرات، آسیاتک، های‌وب، مبین‌نت و زیتل به همراه ذخیره آخرین استراتژی موفق برای هر نوع شبکه و **Quick Settings Tile**.
- **موتور خالص و بدون bloatware (بدون `libxray.so`):** فقط `libbyedpi.so` + `libhev-socks5-tunnel.so` با پشتیبانی کامل از اندروید ۱۲ تا ۱۶ (16KB page-size ready، `minSdk = 26`).
- **اسکنر هوشمند بازی‌ها و اپ‌های گوشی:** تشخیص دقیق تمام اپ‌های نصب‌شده با `QUERY_ALL_PACKAGES`، شناسایی بازی‌ها از طریق کاتالوگ موبایل + `CATEGORY_GAME` + موتورهای بازی (`Unity`/`Unreal`/`Godot`/`Cocos2d`) و تونل انتخابی (Split-Tunnel) تا اپ‌های بانکی و ایرانی همیشه مستقیم بمانند.
- **همگام‌سازی آفلاین دوطرفه با دسکتاپ (QR Code / JSON):** انتقال تم، رنگ‌ها، زبان، فونت، انتخاب دیسکورد/بازی‌ها/اجتماعی و دامنه‌های سفارشی با **اسکن زنده دوربین (CameraX + ZXing)**، انتخاب تصویر QR، کد متنی `BSK1:...` یا فایل JSON بدون سرور واسط.

## پیش‌نیازها و نصب

1. **ویندوز:** [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) را نصب کرده و **`BeshkanSetup.exe`** را اجرا کنید (برای عملکرد کامل WinDivert با دسترسی Administrator اجرا شود).
2. **اندروید (۱۲+ / ۸+):** فایل **`Beshkan-v0.2.1-android.apk`** را از بخش [Releases](https://github.com/arshiatxd/beshkan/releases/tag/v0.2.1) دانلود و نصب نمایید.

### اطلاعات فایل‌های نسخه `0.2.1`
- **نسخه اندروید (`Beshkan-v0.2.1-android.apk`):**
  - حجم: `3,070,895` بایت (~2.93 MB)
  - SHA-256: `FE04A7CBAC221176A8E643906C90D7908F8DA129539584D4F9FA664D3EC6D7D1`
- **نصاب ویندوز (`BeshkanSetup.exe`):**
  - حجم: `3,390,441` بایت (~3.23 MB)
  - SHA-256: `E9A4629E6EA8FFAC7463BB1ACA9C208BC62308F7D7CDEB2C6D6349128B10B606`
- **نسخه قابل حمل ویندوز (`Beshkan-v0.2.1-win-x64.zip`):**
  - حجم: `1,702,142` بایت (~1.62 MB)
  - SHA-256: `3E7395C5C9509C25A3B4EEAA3C79D7E87845D99631A9FC2F72ABB99DB21AF317`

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
