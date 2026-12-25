# راهنمای اپراتورهای ایران و معماری عبور دوجانبه (نسخه 0.2.0)

بشکن به‌صورت هوشمند و خودکار هم **نرم‌افزارهای دسکتاپ و لانچر بازی‌ها** و هم **وبسایت‌ها و مرورگرها** را روی اپراتورهای مختلف ایران پوشش می‌دهد؛ بدون نیاز به تغییر دستی DNS در تنظیمات کارت شبکه ویندوز.

## دو لایه محدودیت و راه‌حل بشکن

1. **فیلترینگ داخلی (DPI / SNI / QUIC / DNS Poisoning):** شامل یوتیوب، دیسکورد، اینستاگرام، واتساپ، تلگرام، X/Twitter، توییچ، ردیت، روبلاکس، کامیونیتی استیم و CDNهای کاور اسپاتیفای.
   - راه‌حل: `Clean Uncensored DNS / DoH` + `KernelShieldService` (تفکیک چندبخشی SNI، Fake TTL داخلی، BadSum/WrongSeq، Disorder، سرکوب `AAAA`/`HTTPS`/`SVCB` و حذف هدفمند `QUIC UDP/443`).
2. **تحریم‌های خارجی (خطاهای 403/451 روی IP ایران):** شامل لانچرها و سرورهای Valorant/Riot، Epic/Fortnite، Rockstar/GTA V، EA/Apex، Battle.net، Ubisoft، Xbox، Minecraft Auth، OpenAI/ChatGPT، Gemini/AI Studio، Claude، Docker/Copilot/Cursor و احراز هویت/API اسپاتیفای.
   - راه‌حل: **Split-Horizon Smart DNS** که در لحظه اتصال، سریع‌ترین سرور DNS تحریم‌شکن (`Electro`، `Radar Game`، `403.online`، `Shecan`، `Begzar`، `Shelter`، `Shatel DNS`) را تست کرده و فقط برای همین دامنه‌ها استفاده می‌کند؛ بدون دستکاری بسته‌های پروکسی معکوس آن‌ها.

## ۱۲ استراتژی اپراتورهای ایران

1. **فراگیر ایران (Universal Multi-Split)** — تفکیک چندبخشی SNI + حذف QUIC + Split-DNS.
2. **خط ثابت (Shatel / TCI)** — Fake SNI ابرآروان و `-L 1`.
3. **موبایل (MCI / Irancell / Rightel)** — Fake TTL کوتاه با آپارات و Disorder.
4. **ضد فیلتر شدید (MCI / TCI Aggressive)** — BadSum + WrongSeq + Disorder.
5. **آسیاتک و های‌وب (Asiatech / HiWeb / ParsOnline)** — BadSum + Disorder با Fake SNI دیجی‌کالا.
6. **مبین‌نت و زیتل (MobinNet / Zitel / TD-LTE)** — Fake TTL کوتاه با اسنپ و Disorder.
7. **SNI داخلی چندمرحله‌ای (Domestic SNI Cascade)** — ترکیب SNIهای اسنپ، آپارات و دیجی‌کالا.
8. **حالت معکوس تطبیقی (Adaptive Disorder)** — BadSum + Disorder با Cloudflare.
9. **تفکیک سبک با تأخیر کم (Low-Latency Split)** — مناسب شبکه‌های پایدار و گیمینگ.
10. **حالت سنگین هسته (Fake + WrongSeq + DisOOB)** — برای بازرسی عمیق بسته‌ها.
11. **فریب CDN جهانی (Global CDN Fake SNI + OOB)** — با Fake SNIهای جهانی و DNS پشتیبان.
12. **پروکسی خالص (بدون درایور - Multi-Split)** — حالت پشتیبان بدون نیاز به WinDivert.

آخرین استراتژی موفق روی اینترنت شما ذخیره می‌شود (`LastWorkingStrategyName`) تا در اتصال‌های بعدی سریع‌تر و در اولویت اول تست شود.

## نکات مهم

- **دیسکورد دسکتاپ:** پشتیبانی از `phoenix-*` و `app-*` در نسخه‌های Stable، PTB، Canary و Development به‌همراه `UdpDesyncService` (IPv4 + IPv6، پورت `3479`، ریدایرکت DNS لایه صوتی).
- **تلگرام دسکتاپ:** پشتیبانی از تفکیک بسته‌های TCP/443 روی رنج IP دیتاسنترهای تلگرام به‌همراه دکمه سریع «پروکسی تلگرام (1080)».
- **اسپاتیفای:** احراز هویت/API از طریق Split-Horizon Anti-Sanction DNS و تصاویر کاور/CDNها از طریق مسیر بدون سانسور عبور داده می‌شوند.
