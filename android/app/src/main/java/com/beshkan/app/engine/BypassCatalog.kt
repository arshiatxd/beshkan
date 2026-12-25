package com.beshkan.app.engine

import com.beshkan.app.model.BypassStrategy
import com.beshkan.app.model.ManagedAppEntry

object BypassCatalog {
    val iranStrategies: List<BypassStrategy> = listOf(
        BypassStrategy(
            id = "ir-universal",
            nameFa = "فراگیر ایران (Universal Multi-Split)",
            nameEn = "Universal Multi-Split",
            shortLabel = "Universal Multi-Split",
            descriptionFa = "بهینه‌ترین ترکیب تفکیک چندبخشی SNI، حذف QUIC و Split-DNS برای همه اپراتورها",
            descriptionEn = "Balanced multi-split SNI desync for all Iranian ISPs",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-s", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1:4:8+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1+s", "-d", "3+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1+s", "-f", "-1+s", "-t", "6", "-Q", "rand", "-n", "speed.cloudflare.com", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-o", "1", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-cellular-micro",
            nameFa = "موبایل (Cellular Micro-Split + OOB)",
            nameEn = "Cellular Micro-Split + OOB",
            shortLabel = "Cellular Micro-Split",
            descriptionFa = "بهینه‌شده از DiscordShield برای اینترنت سیم‌کارت همراه اول، ایرانسل و رایتل",
            descriptionEn = "Tuned from DiscordShield for MCI, Irancell, and Rightel cellular DPI",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "1", "-L", "1",
                "-r", "1+s", "-s", "1:2:8+s", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-q", "1", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-o", "1", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-cellular-disorder",
            nameFa = "موبایل معکوس (MCI / Irancell / Rightel)",
            nameEn = "MCI / Irancell / Rightel Disorder",
            shortLabel = "Mobile Disorder",
            descriptionFa = "ترکیب Disorder و جعل آپارات ویژه خطوط موبایل با TTL کوتاه",
            descriptionEn = "Disorder + domestic SNI spoof for Iranian mobile carriers",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "1", "-L", "1",
                "-r", "1+s", "-d", "1+s", "-s", "2+s", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-f", "-1+s", "-t", "3", "-Q", "rand", "-n", "www.aparat.com", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-s", "1:2:8+s", "-o", "1", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-home-shatel",
            nameFa = "خط ثابت (Shatel / TCI)",
            nameEn = "Home ISP (Shatel / TCI)",
            shortLabel = "Shatel / TCI",
            descriptionFa = "بهینه‌شده برای شاتل، مخابرات و فیبر با Fake SNI ابرآروان",
            descriptionEn = "Tuned for Shatel, TCI, and home fiber networks",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-s", "1+s", "-f", "-1+s", "-t", "5", "-Q", "rand", "-n", "www.arvancloud.ir", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-d", "1+s", "-s", "3+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1:4:8+s", "-o", "1", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-domestic-lowttl",
            nameFa = "SNI داخلی با TTL کوتاه (Mobile)",
            nameEn = "Domestic SNI (Low TTL)",
            shortLabel = "Domestic Low-TTL",
            descriptionFa = "ارسال Fake ClientHello داخلی اسنپ و آپارات با TTL کوتاه",
            descriptionEn = "Low-TTL domestic SNI spoof using snapp.ir and aparat.com",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "1", "-L", "1",
                "-r", "1+s", "-f", "-1+s", "-t", "2", "-Q", "rand", "-n", "www.snapp.ir", "-s", "1+s", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-s", "1:4:8+s", "-f", "-1+s", "-t", "3", "-Q", "rand", "-n", "www.aparat.com", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-aggressive",
            nameFa = "ضد فیلتر شدید (MCI / TCI Aggressive)",
            nameEn = "Aggressive Split + Disorder",
            shortLabel = "Aggressive",
            descriptionFa = "تفکیک عمیق با Disorder و Fake SNI برای خطوط بسیار محدود",
            descriptionEn = "Heavy multi-split and disorder for strict DPI",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-d", "1+s", "-s", "1:3:5+s", "-M", "h,d,r",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-f", "-1+s", "-t", "5", "-Q", "rand", "-n", "www.aparat.com", "-d", "2+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-o", "1", "-r", "1+s", "-s", "1+s", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-asiatech-hiweb",
            nameFa = "آسیاتک و های‌وب (Asiatech / HiWeb)",
            nameEn = "Asiatech / HiWeb / ParsOnline",
            shortLabel = "Asiatech / HiWeb",
            descriptionFa = "مناسب آسیاتک، های‌وب، پارس‌آنلاین و پیشگامان",
            descriptionEn = "Tuned for Asiatech, HiWeb, ParsOnline, and Pishgaman",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-s", "2:3:5+s", "-d", "2+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-f", "-1+s", "-t", "6", "-Q", "rand", "-n", "www.digikala.com", "-s", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-o", "1", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-tdlte",
            nameFa = "مبین‌نت و زیتل (TD-LTE)",
            nameEn = "MobinNet / Zitel (TD-LTE)",
            shortLabel = "TD-LTE",
            descriptionFa = "مناسب مودم‌های TD-LTE مبین‌نت و زیتل",
            descriptionEn = "Tuned for MobinNet and Zitel TD-LTE networks",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-f", "-1+s", "-t", "4", "-Q", "rand", "-n", "www.snapp.ir", "-d", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1:4:8+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-o", "1", "-d", "2+s", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-domestic-cascade",
            nameFa = "SNI داخلی چندمرحله‌ای",
            nameEn = "Domestic SNI Cascade",
            shortLabel = "SNI Cascade",
            descriptionFa = "فریب چندمرحله‌ای با SNIهای داخلی اسنپ، آپارات و دیجی‌کالا",
            descriptionEn = "Multi-stage domestic SNI cascade spoof",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-f", "-1+s", "-t", "6", "-Q", "rand", "-n", "www.snapp.ir", "-s", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1:4:8+s", "-f", "-1+s", "-t", "8", "-Q", "rand", "-n", "www.aparat.com", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1+s", "-f", "-1+s", "-t", "5", "-Q", "rand", "-n", "www.digikala.com", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-adaptive-disorder",
            nameFa = "حالت معکوس تطبیقی",
            nameEn = "Adaptive Disorder",
            shortLabel = "Adaptive Disorder",
            descriptionFa = "تفکیک معکوس با جعل Cloudflare",
            descriptionEn = "Reverse split disorder with Cloudflare spoof",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-s", "1+s", "-d", "3+s", "-r", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1+s", "-f", "-1+s", "-t", "6", "-Q", "rand", "-n", "speed.cloudflare.com", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-low-latency",
            nameFa = "تفکیک سبک با تأخیر کم",
            nameEn = "Low-Latency Split",
            shortLabel = "Low-Latency",
            descriptionFa = "سریع و کم‌تأخیر برای گیمینگ و شبکه‌های پایدار",
            descriptionEn = "Fast lightweight split for gaming and stable lines",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-s", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-d", "1+s", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-xray-frag-tls",
            nameFa = "تکه‌سازی زمان‌دار Xray (SabaNet / Fiber)",
            nameEn = "Xray Timed Fragment (SabaNet / Fiber)",
            shortLabel = "Xray Fragment",
            descriptionFa = "تکه‌سازی زمان‌دار ClientHello بدون سرور VPN، ویژه صبانت، فیبر و ADSL",
            descriptionEn = "Configless timed TLS ClientHello fragmentation for SabaNet, Fiber, and ADSL",
            cellularFriendly = true,
            proxyArgs = emptyList(),
            xrayFragment = com.beshkan.app.model.XrayFragmentSpec("tlshello", "10-20", "10-20")
        ),
        BypassStrategy(
            id = "ir-sabanet-tlsminor",
            nameFa = "صبانت و فیبر (SabaNet / TLS-Minor)",
            nameEn = "SabaNet / Fiber (TLS-Minor)",
            shortLabel = "SabaNet TLS-Minor",
            descriptionFa = "بهینه‌شده برای DPI صبانت، رسپینا و فیبر با TLS-Minor و -L 3",
            descriptionEn = "Tuned for SabaNet, Respina, and Fiber with TLS-Minor and -L 3",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "3", "-m", "1",
                "-r", "1+s", "-s", "1:3:2+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "3+s", "-s", "1+s", "-d", "2+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-m", "1", "-r", "1+s", "-q", "1+s", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-xray-frag-micro",
            nameFa = "میکرو‌فراگمنت عمیق Xray (Deep DPI)",
            nameEn = "Xray Deep Micro-Fragment",
            shortLabel = "Xray Micro-Frag",
            descriptionFa = "تکه‌سازی ۲ تا ۵ بایتی زمان‌دار بدون VPN برای DPIهای سخت‌گیر",
            descriptionEn = "Configless 2-5 byte timed fragmentation for deep stateful DPI",
            cellularFriendly = true,
            proxyArgs = emptyList(),
            xrayFragment = com.beshkan.app.model.XrayFragmentSpec("1-3", "2-5", "2-6")
        ),
        BypassStrategy(
            id = "ir-xray-frag-slow",
            nameFa = "فراگمنت آهسته Xray (SabaNet Strict)",
            nameEn = "Xray Slow Fragment (Strict TIC)",
            shortLabel = "Xray Slow-Frag",
            descriptionFa = "تکه‌سازی آهسته با تاخیر ۱۵-۳۰ms ویژه محدودیت شدید صبانت و زیرساخت",
            descriptionEn = "Slow 15-30ms timed fragmentation for strict SabaNet and TIC DPI",
            cellularFriendly = true,
            proxyArgs = emptyList(),
            xrayFragment = com.beshkan.app.model.XrayFragmentSpec("tlshello", "5-12", "15-30")
        ),
        BypassStrategy(
            id = "ir-fiber-origfake",
            nameFa = "فیبر و پیشگامان (Pishgaman / Fanava)",
            nameEn = "Fiber / Pishgaman / Fanava",
            shortLabel = "Fiber / Pishgaman",
            descriptionFa = "تفکیک رکورد ۳+s و جعل SNI دیجی‌کالا با -Q orig ویژه پیشگامان و فن‌آوا",
            descriptionEn = "TLSRec 3+s with orig fake SNI for Pishgaman, Fanava, and Fiber",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "3",
                "-r", "3+s", "-s", "1:4:4+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-f", "-1+s", "-t", "5", "-Q", "orig", "-n", "www.digikala.com", "-s", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-d", "1+s", "-o", "1", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-adsl-disoob",
            nameFa = "ADSL و رسپینا (Respina / Afranet)",
            nameEn = "ADSL / Respina / Afranet (DisOOB)",
            shortLabel = "Respina / DisOOB",
            descriptionFa = "ترکیب DisOOB، تفکیک چندبخشی و OOB خودتطبیق ویژه رسپینا و افرانت",
            descriptionEn = "DisOOB and multi-split for Respina, Afranet, and home ADSL",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "3",
                "-r", "1+s", "-q", "1+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1:2:6+s", "-d", "2+s", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-o", "1", "-e", "a", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-cellular-tlsrec",
            nameFa = "موبایل و TD-LTE پیشرفته (TLS-Minor)",
            nameEn = "Mobile / TD-LTE (TLS-Minor + DisOOB)",
            shortLabel = "Mobile TLS-Minor",
            descriptionFa = "ترکیب TLS-Minor، تفکیک ریز و DisOOB ویژه سیم‌کارت و TD-LTE",
            descriptionEn = "TLS-Minor + micro-split + DisOOB for cellular and TD-LTE",
            cellularFriendly = true,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "1", "-L", "3", "-m", "1",
                "-r", "1+s", "-s", "1:2:8+s", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-q", "1+s", "-M", "h,d",
                "-A", "torst,ssl_err", "-r", "1+s", "-f", "-1+s", "-t", "3", "-Q", "orig", "-n", "www.aparat.com", "-s", "1+s", "-M", "h,d"
            )
        ),
        BypassStrategy(
            id = "ir-global-cdn",
            nameFa = "فریب CDN جهانی + OOB",
            nameEn = "Global CDN Fake SNI + OOB",
            shortLabel = "Global CDN + OOB",
            descriptionFa = "جعل SNIهای جهانی همراه با OOB",
            descriptionEn = "Global CDN fake SNI with OOB fallback",
            cellularFriendly = false,
            proxyArgs = listOf(
                "ciadpi", "-K", "t,h", "-T", "2", "-L", "1",
                "-r", "1+s", "-s", "1+s", "-f", "-1+s", "-t", "8", "-Q", "rand", "-n", "www.google.com", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-s", "1+s", "-f", "-1+s", "-t", "10", "-Q", "rand", "-n", "cdn.jsdelivr.net", "-M", "h,d",
                "-A", "torst,redirect,ssl_err", "-r", "1+s", "-o", "1", "-M", "h,d"
            )
        )
    )

    fun orderedStrategies(isCellular: Boolean, lastWorkingId: String): List<BypassStrategy> {
        val primary = if (isCellular) {
            iranStrategies.filter { it.cellularFriendly } + iranStrategies.filter { !it.cellularFriendly }
        } else {
            iranStrategies.filter { !it.cellularFriendly } + iranStrategies.filter { it.cellularFriendly }
        }
        val base = if (isCellular) {
            primary
        } else {
            listOfNotNull(iranStrategies.firstOrNull { it.id == "ir-universal" }) +
                primary.filter { it.id != "ir-universal" }
        }
        if (lastWorkingId.isBlank()) return base
        val saved = base.firstOrNull { it.id == lastWorkingId } ?: return base
        return listOf(saved) + base.filter { it.id != lastWorkingId }
    }

    val discordPackages: List<String> = listOf(
        "com.discord",
        "com.discord.beta",
        "com.discord.canary"
    )

    val browserPackages: List<String> = listOf(
        "com.android.chrome",
        "com.chrome.beta",
        "com.chrome.dev",
        "org.mozilla.firefox",
        "org.mozilla.firefox_beta",
        "com.brave.browser",
        "com.microsoft.emmx",
        "com.opera.browser",
        "com.opera.mini.native",
        "com.opera.gx",
        "com.sec.android.app.sbrowser",
        "com.vivaldi.browser",
        "com.duckduckgo.mobile.android",
        "com.kiwibrowser.browser",
        "com.yandex.browser",
        "com.mi.globalbrowser",
        "com.android.browser",
        "com.huawei.browser",
        "org.bromite.bromite",
        "us.spotco.fennec_dos",
        "com.ecosia.android",
        "com.qwant.liberty"
    )

    val irDirectExclusions: Set<String> = setOf(
        "shaparak.ir", "aparat.com", "digikala.com", "snapp.ir", "snappfood.ir",
        "divar.ir", "torob.com", "cafebazaar.ir", "myket.ir", "bale.ai",
        "eitaa.com", "rubika.ir", "splus.ir", "ble.ir", "filimo.com",
        "namava.ir", "telewebion.com", "tapsi.ir", "basalam.com", "emalls.ir",
        "varzesh3.com", "arvancloud.ir", "parspack.com", "iran.ir", "gov.ir"
    )

    val gamePresets: List<ManagedAppEntry> = listOf(
        ManagedAppEntry("pubg", "PUBG Mobile", listOf("com.tencent.ig", "com.pubg.krmobile", "com.rekoo.pubgm", "com.vng.pubgmobile"), listOf("pubg.com", "pubgmobile.com", "krafton.com", "battlegrounds.com", "gcloudcs.com"), isPreset = true, iconKey = "pubg"),
        ManagedAppEntry("codm", "Call of Duty: Mobile", listOf("com.activision.callofduty.shooter", "com.garena.game.codm"), listOf("callofduty.com", "activision.com", "demonware.net", "battle.net"), isPreset = true, iconKey = "codm"),
        ManagedAppEntry("brawlstars", "Brawl Stars", listOf("com.supercell.brawlstars"), listOf("supercell.com", "brawlstarsgame.com", "supercell.net"), isPreset = true, iconKey = "brawlstars"),
        ManagedAppEntry("clashroyale", "Clash Royale", listOf("com.supercell.clashroyale"), listOf("supercell.com", "clashroyale.com", "supercell.net"), isPreset = true, iconKey = "clashroyale"),
        ManagedAppEntry("clashofclans", "Clash of Clans", listOf("com.supercell.clashofclans"), listOf("supercell.com", "clashofclans.com", "supercell.net"), isPreset = true, iconKey = "clashofclans"),
        ManagedAppEntry("roblox", "Roblox", listOf("com.roblox.client"), listOf("roblox.com", "rbxcdn.com", "apis.roblox.com", "auth.roblox.com", "realtime.roblox.com", "games.roblox.com", "thumbnails.roblox.com"), isPreset = true, iconKey = "roblox"),
        ManagedAppEntry("minecraft", "Minecraft", listOf("com.mojang.minecraftpe"), listOf("minecraft.net", "mojang.com", "api.minecraftservices.com", "xboxlive.com", "playfabapi.com"), isPreset = true, iconKey = "minecraft"),
        ManagedAppEntry("hoyoverse", "Genshin Impact", listOf("com.miHoYo.GenshinImpact"), listOf("hoyoverse.com", "mihoyo.com", "hoyolab.com"), isPreset = true, iconKey = "hoyoverse"),
        ManagedAppEntry("starrail", "Honkai: Star Rail", listOf("com.HoYoverse.hkrpgoversea"), listOf("starrail.com", "hoyoverse.com", "mihoyo.com", "hoyolab.com"), isPreset = true, iconKey = "starrail"),
        ManagedAppEntry("wuwa", "Wuthering Waves", listOf("com.kurogame.wutheringwaves.global"), listOf("kurogames.com", "wutheringwaves.kurogames.com"), isPreset = true, iconKey = "wuwa"),
        ManagedAppEntry("wildrift", "Wild Rift / Riot", listOf("com.riotgames.league.wildrift", "com.riotgames.league.teamfighttactics", "com.riotgames.mobile.leagueconnect"), listOf("riotgames.com", "riotcdn.net", "auth.riotgames.com", "pvp.net", "leagueoflegends.com"), isPreset = true, iconKey = "wildrift"),
        ManagedAppEntry("valorant", "Valorant / Riot", listOf("com.riotgames.valorant"), listOf("playvalorant.com", "valorant.com", "riotgames.com", "riotcdn.net", "auth.riotgames.com", "pvp.net", "rgpub.io"), isPreset = true, iconKey = "valorant"),
        ManagedAppEntry("freefire", "Free Fire", listOf("com.dts.freefireth", "com.dts.freefiremax"), listOf("garena.com", "freefiremobile.com", "ggblueshark.com"), isPreset = true, iconKey = "freefire"),
        ManagedAppEntry("mlbb", "Mobile Legends", listOf("com.mobile.legends"), listOf("mobilelegends.com", "moonton.com", "youngjoygame.com"), isPreset = true, iconKey = "mlbb"),
        ManagedAppEntry("fcmobile", "EA Sports FC Mobile", listOf("com.ea.gp.fifamobile"), listOf("ea.com", "accounts.ea.com", "origin.com", "electronicarts.com", "tnt-ea.com"), isPreset = true, iconKey = "fcmobile"),
        ManagedAppEntry("efootball", "eFootball", listOf("jp.konami.pesam"), listOf("konami.com", "konami.net", "efootball.com"), isPreset = true, iconKey = "efootball"),
        ManagedAppEntry("epic", "Epic Games / Fortnite", listOf("com.epicgames.portal", "com.epicgames.fortnite"), listOf("store.epicgames.com", "epicgames.com", "unrealengine.com", "ol.epicgames.com", "fortnite.com", "epicgames.dev", "epicgamescdn.com"), isPreset = true, iconKey = "epic"),
        ManagedAppEntry("steam", "Steam", listOf("com.valvesoftware.android.steam.community"), listOf("store.steampowered.com", "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com", "steamgames.com", "steam-chat.com", "valvesoftware.com"), isPreset = true, iconKey = "steam"),
        ManagedAppEntry("amongus", "Among Us", listOf("com.innersloth.spacemafia"), listOf("innersloth.com", "playfabapi.com"), isPreset = true, iconKey = "amongus"),
        ManagedAppEntry("stumbleguys", "Stumble Guys", listOf("com.kitkagames.fallbuddies"), listOf("scopely.com", "stumbleguys.com"), isPreset = true, iconKey = "stumbleguys"),
        ManagedAppEntry("rocketleague", "Rocket League Sideswipe", listOf("com.Psyonix.RL2D"), listOf("rocketleague.com", "psyonix.com", "epicgames.com", "ol.epicgames.com"), isPreset = true, iconKey = "rocketleague"),
        ManagedAppEntry("ea", "EA App", listOf("com.ea.gp.apexlegendsmobilefps", "com.ea.game.pvz2_row"), listOf("ea.com", "accounts.ea.com", "origin.com", "respawn.com", "x.ea.com", "electronicarts.com"), isPreset = true, iconKey = "ea"),
        ManagedAppEntry("battlenet", "Battle.net", listOf("com.blizzard.messenger", "com.blizzard.wtcg.hearthstone", "com.blizzard.diablo.immortal"), listOf("battle.net", "blizzard.com", "activision.com", "callofduty.com", "demonware.net"), isPreset = true, iconKey = "battlenet"),
        ManagedAppEntry("ubisoft", "Ubisoft Connect", listOf("com.ubisoft.uplay"), listOf("ubisoft.com", "ubi.com", "uplay.com", "rainbow6.com"), isPreset = true, iconKey = "ubisoft"),
        ManagedAppEntry("rockstar", "Rockstar Games", listOf("com.rockstargames.gtasa", "com.rockstargames.gtavc"), listOf("rockstargames.com", "socialclub.rockstargames.com", "rsg.sc", "take2games.com"), isPreset = true, iconKey = "rockstar"),
        ManagedAppEntry("xbox", "Xbox", listOf("com.microsoft.xboxone.smartglass", "com.gamepass"), listOf("xboxlive.com", "xbox.com", "playfabapi.com"), isPreset = true, iconKey = "xbox"),
        ManagedAppEntry("lol", "League of Legends", emptyList(), listOf("leagueoflegends.com", "riotgames.com", "riotcdn.net", "pvp.net", "auth.riotgames.com"), isPreset = true, iconKey = "lol")
    )

    val socialPresets: List<ManagedAppEntry> = listOf(
        ManagedAppEntry(
            "telegram", "Telegram",
            listOf("org.telegram.messenger", "org.telegram.messenger.web", "org.telegram.plus", "org.thunderdog.challegram", "com.radolyn.ayugram", "tw.nekomimi.nekogram"),
            listOf(
                "web.telegram.org", "webk.telegram.org", "webz.telegram.org", "weba.telegram.org",
                "telegram.org", "kws1.web.telegram.org", "kws2.web.telegram.org", "kws3.web.telegram.org",
                "kws4.web.telegram.org", "kws5.web.telegram.org", "zws1.web.telegram.org", "zws2.web.telegram.org",
                "zws3.web.telegram.org", "zws4.web.telegram.org", "zws5.web.telegram.org",
                "pluto.web.telegram.org", "venus.web.telegram.org", "aurora.web.telegram.org",
                "vesta.web.telegram.org", "flora.web.telegram.org", "t.me", "telegram.me",
                "telesco.pe", "cdn-telegram.org", "cdn1.cdn-telegram.org", "cdn4.cdn-telegram.org",
                "cdn5.cdn-telegram.org", "telegram-cdn.org", "api.telegram.org", "core.telegram.org",
                "telegra.ph", "tx.me", "tg.dev"
            ),
            isSocial = true, isPreset = true, iconKey = "telegram"
        ),
        ManagedAppEntry(
            "whatsapp", "WhatsApp",
            listOf("com.whatsapp", "com.whatsapp.w4b"),
            listOf(
                "web.whatsapp.com", "whatsapp.com", "www.whatsapp.com", "whatsapp.net",
                "static.whatsapp.net", "media.whatsapp.net", "wa.me", "v.whatsapp.net",
                "mmg.whatsapp.net", "mmx-ds.cdn.whatsapp.net", "g.whatsapp.net",
                "dit.whatsapp.net", "pps.whatsapp.net", "c.whatsapp.net", "s.whatsapp.net",
                "api.whatsapp.com", "chat.whatsapp.com", "call.whatsapp.com", "static.xx.fbcdn.net"
            ),
            isSocial = true, isPreset = true, iconKey = "whatsapp"
        ),
        ManagedAppEntry(
            "instagram", "Instagram",
            listOf("com.instagram.android", "com.instagram.lite", "com.instander.android"),
            listOf(
                "www.instagram.com", "instagram.com", "i.instagram.com", "b.i.instagram.com",
                "api.instagram.com", "gateway.instagram.com", "static.cdninstagram.com",
                "cdninstagram.com", "scontent.cdninstagram.com", "graph.instagram.com",
                "edge-chat.instagram.com", "lookaside.instagram.com", "graph.facebook.com",
                "chat-e2ee.facebook.com", "rupload.facebook.com", "fbsbx.com",
                "fbcdn.net", "connect.facebook.net", "threads.net", "threads.com"
            ),
            isSocial = true, isPreset = true, iconKey = "instagram"
        ),
        ManagedAppEntry(
            "youtube", "YouTube",
            listOf("com.google.android.youtube", "com.google.android.apps.youtube.music", "app.revanced.android.youtube", "com.google.android.apps.youtube.creator"),
            listOf(
                "www.youtube.com", "youtube.com", "m.youtube.com", "music.youtube.com",
                "studio.youtube.com", "youtu.be", "i.ytimg.com", "i9.ytimg.com",
                "s.ytimg.com", "ytimg.com", "yt3.ggpht.com", "yt4.ggpht.com",
                "ggpht.com", "googlevideo.com", "youtubei.googleapis.com",
                "youtube.googleapis.com", "youtube-nocookie.com", "lh3.googleusercontent.com",
                "googleusercontent.com", "gvt1.com"
            ),
            isSocial = true, isPreset = true, iconKey = "youtube"
        ),
        ManagedAppEntry(
            "twitter", "X / Twitter",
            listOf("com.twitter.android", "com.twitter.android.lite"),
            listOf(
                "x.com", "www.x.com", "twitter.com", "www.twitter.com",
                "api.x.com", "api.twitter.com", "abs.twimg.com", "pbs.twimg.com",
                "video.twimg.com", "ton.twimg.com", "twimg.com", "t.co", "mobile.x.com"
            ),
            isSocial = true, isPreset = true, iconKey = "twitter"
        ),
        ManagedAppEntry(
            "twitch", "Twitch",
            listOf("tv.twitch.android.app"),
            listOf(
                "www.twitch.tv", "twitch.tv", "gql.twitch.tv", "api.twitch.tv",
                "id.twitch.tv", "static-cdn.jtvnw.net", "jtvnw.net", "ttvnw.net",
                "twitchcdn.net", "usher.ttvnw.net", "irc-ws.chat.twitch.tv"
            ),
            isSocial = true, isPreset = true, iconKey = "twitch"
        ),
        ManagedAppEntry(
            "spotify", "Spotify",
            listOf("com.spotify.music", "com.spotify.lite"),
            listOf(
                "open.spotify.com", "spotify.com", "api.spotify.com", "api-partner.spotify.com",
                "accounts.spotify.com", "spclient.wg.spotify.com", "gew1-spclient.spotify.com",
                "gae2-spclient.spotify.com", "guc3-spclient.spotify.com", "apresolve.spotify.com",
                "login5.spotify.com", "clienttoken.spotify.com", "dealer.spotify.com",
                "i.scdn.co", "mosaic.scdn.co", "image-cdn-ak.spotifycdn.com",
                "image-cdn-fa.spotifycdn.com", "pickasso.spotifycdn.com", "daily-mix.scdn.co",
                "audio-fa.scdn.co", "audio-ak.scdn.co", "audio-ak-spotify-com.akamaized.net",
                "scdn.co", "spotifycdn.com", "spoti.fi"
            ),
            isSocial = true, isPreset = true, iconKey = "spotify"
        ),
        ManagedAppEntry(
            "soundcloud", "SoundCloud",
            listOf("com.soundcloud.android"),
            listOf("soundcloud.com", "www.soundcloud.com", "m.soundcloud.com", "api.soundcloud.com", "api-v2.soundcloud.com", "sndcdn.com", "i1.sndcdn.com", "a-v2.sndcdn.com"),
            isSocial = true, isPreset = true, iconKey = "soundcloud"
        ),
        ManagedAppEntry(
            "reddit", "Reddit",
            listOf("com.reddit.frontpage"),
            listOf("www.reddit.com", "reddit.com", "sh.reddit.com", "old.reddit.com", "oauth.reddit.com", "gateway.reddit.com", "redd.it", "redditstatic.com", "redditmedia.com", "i.redd.it", "v.redd.it"),
            isSocial = true, isPreset = true, iconKey = "reddit"
        ),
        ManagedAppEntry(
            "threads", "Threads",
            listOf("com.instagram.barcelona"),
            listOf("www.threads.net", "threads.net", "www.threads.com", "threads.com", "static.cdninstagram.com", "cdninstagram.com"),
            isSocial = true, isPreset = true, iconKey = "threads"
        ),
        ManagedAppEntry(
            "pinterest", "Pinterest",
            listOf("com.pinterest"),
            listOf("www.pinterest.com", "pinterest.com", "i.pinimg.com", "v.pinimg.com", "s.pinimg.com", "pinimg.com", "pin.it"),
            isSocial = true, isPreset = true, iconKey = "pinterest"
        ),
        ManagedAppEntry(
            "tiktok", "TikTok",
            listOf("com.zhiliaoapp.musically", "com.ss.android.ugc.trill"),
            listOf("www.tiktok.com", "tiktok.com", "m.tiktok.com", "vm.tiktok.com", "tiktokcdn.com", "tiktokv.com", "api.tiktokv.com", "ttwstatic.com", "musical.ly"),
            isSocial = true, isPreset = true, iconKey = "tiktok"
        ),
        ManagedAppEntry(
            "kick", "Kick",
            listOf("com.kick.mobile"),
            listOf("kick.com", "www.kick.com", "player.kick.com", "files.kick.com", "stream.kick.com", "ws-us2.pusher.com", "edge.ivschannels.net"),
            isSocial = true, isPreset = true, iconKey = "kick"
        ),
        ManagedAppEntry(
            "teamspeak", "TeamSpeak",
            listOf("com.teamspeak.ts3client"),
            listOf("teamspeak.com", "www.teamspeak.com", "myteamspeak.com", "api.myteamspeak.com", "teamspeak.org"),
            isSocial = true, isPreset = true, iconKey = "teamspeak"
        ),
        ManagedAppEntry(
            "facebook", "Facebook / Messenger",
            listOf("com.facebook.katana", "com.facebook.lite", "com.facebook.orca"),
            listOf("www.facebook.com", "facebook.com", "m.facebook.com", "graph.facebook.com", "messenger.com", "fbcdn.net", "fbsbx.com", "connect.facebook.net"),
            isSocial = true, isPreset = true, iconKey = "facebook"
        ),
        ManagedAppEntry(
            "chatgpt", "ChatGPT / OpenAI",
            listOf("com.openai.chatgpt"),
            listOf("chatgpt.com", "www.chatgpt.com", "openai.com", "api.openai.com", "platform.openai.com", "auth.openai.com", "cdn.oaistatic.com", "oaistatic.com", "oaiusercontent.com", "sora.com"),
            isSocial = true, isPreset = true, iconKey = "chatgpt"
        ),
        ManagedAppEntry(
            "gemini", "Google Gemini / AI Studio",
            listOf("com.google.android.apps.bard"),
            listOf("gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com", "makersuite.google.com", "notebooklm.google.com", "ai.google.dev", "bard.google.com"),
            isSocial = true, isPreset = true, iconKey = "gemini"
        ),
        ManagedAppEntry(
            "claude", "Claude / Anthropic",
            listOf("com.anthropic.claude"),
            listOf("claude.ai", "www.claude.ai", "anthropic.com", "api.anthropic.com", "console.anthropic.com", "claudeusercontent.com"),
            isSocial = true, isPreset = true, iconKey = "claude"
        ),
        ManagedAppEntry(
            "devapis", "GitHub / Copilot / Dev APIs",
            listOf("com.github.android"),
            listOf("github.com", "api.github.com", "raw.githubusercontent.com", "objects.githubusercontent.com", "githubassets.com", "api.githubcopilot.com", "gitlab.com", "huggingface.co", "registry-1.docker.io", "registry.npmjs.org", "pypi.org", "cursor.sh", "cursor.com"),
            isSocial = true, isPreset = true, iconKey = "devapis"
        )
    )

    val discordDomains: List<String> = listOf(
        "discord.com", "discord.gg", "discordapp.com", "discordapp.net",
        "discord.media", "discordcdn.com", "discord.co", "discord.gift",
        "discord.new", "discord.design", "discord.dev", "discordstatus.com",
        "dis.gd", "inv.wtf", "discordsays.com", "gateway.discord.gg",
        "latency.discord.media", "media.discordapp.net", "cdn.discordapp.com",
        "images-ext-1.discordapp.net", "images-ext-2.discordapp.net",
        "router.discordapp.net", "dl2.discordapp.net", "stable.dl2.discordapp.net",
        "dl.discordapp.net", "static.discord.com", "static-edge.discord.com"
    )

    val knownGamePublisherPrefixes: List<String> = listOf(
        "com.supercell.", "com.tencent.ig", "com.pubg.", "com.riotgames.",
        "com.miHoYo.", "com.HoYoverse.", "com.kurogame.", "com.epicgames.",
        "com.activision.", "com.garena.", "com.dts.freefire", "com.mojang.",
        "com.roblox.", "com.ea.gp.", "com.ea.game.", "com.gameloft.",
        "com.nianticlabs.", "com.king.", "com.rovio.", "com.kiloo.",
        "com.miniclip.", "com.zynga.", "com.kabam.", "com.netease.",
        "com.bandainamcoent.", "com.square_enix.", "jp.konami.", "com.sega."
    )

    val gameEngineLibraries: Map<String, String> = mapOf(
        "libunity.so" to "Unity",
        "libil2cpp.so" to "Unity IL2CPP",
        "libUE4.so" to "Unreal 4",
        "libUnreal.so" to "Unreal 5",
        "libgodot_android.so" to "Godot",
        "libcocos2dcpp.so" to "Cocos2d",
        "libcocos2djs.so" to "Cocos2d-JS"
    )

    fun isExcludedDirectDomain(host: String): Boolean {
        val h = host.trim().trimEnd('.').lowercase()
        if (h.isEmpty()) return false
        if (h == "ir" || h.endsWith(".ir")) return true
        return irDirectExclusions.any { ex -> h == ex || h.endsWith(".$ex") }
    }

    fun findGamePreset(id: String): ManagedAppEntry? =
        gamePresets.firstOrNull { it.id.equals(id.trim(), ignoreCase = true) }

    fun findSocialPreset(id: String): ManagedAppEntry? =
        socialPresets.firstOrNull { it.id.equals(id.trim(), ignoreCase = true) }
}
