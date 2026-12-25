namespace Beshkan.Services;

using Beshkan.Models;

public static class BypassCatalog
{
    public static IReadOnlyList<BypassStrategy> IranStrategies { get; } = new List<BypassStrategy>
    {
        new()
        {
            Name = "فراگیر ایران (Universal Multi-Split)",
            Description = "بهینه‌ترین ترکیب تفکیک چندبخشی SNI، حذف QUIC و Split-DNS برای همه اپراتورها",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1:4:8+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1+s -d 3+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1+s -f -1+s -t 6 -Q rand -n speed.cloudflare.com -M h,d -A torst,redirect,ssl_err -r 1+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.MultiSplit, "www.arvancloud.ir", 5, true)
        },
        new()
        {
            Name = "خط ثابت (Shatel / TCI)",
            Description = "بهینه‌شده برای شاتل، مخابرات و فیبر با Fake SNI ابرآروان و -L 1",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1+s -f -1+s -t 5 -Q rand -n www.arvancloud.ir -M h,d -A torst,redirect,ssl_err -r 1+s -d 1+s -s 3+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1:4:8+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeDomesticTtlSplit, "www.arvancloud.ir", 5, true)
        },
        new()
        {
            Name = "موبایل (MCI / Irancell / Rightel)",
            Description = "تفکیک چندمرحله‌ای SNI و جعل آپارات ویژه همراه اول، ایرانسل و رایتل",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1:6:4+s -M h,d -A torst,redirect,ssl_err -r 1+s -f -1+s -t 4 -Q rand -n www.aparat.com -M h,d -A torst,redirect,ssl_err -r 1+s -d 1+s -s 3+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeDomesticTtlDisorder, "www.aparat.com", 4, true)
        },
        new()
        {
            Name = "ضد فیلتر شدید (MCI / TCI Aggressive)",
            Description = "ارسال بسته‌های جعلی BadSum + WrongSeq همراه با Disorder برای خطوط بسیار محدود",
            EngineArguments = "-9 --fake-gen 10 --reverse-frag -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -d 1+s -s 1:3:5+s -M h,d,r -A torst,redirect,ssl_err -r 1+s -f -1+s -t 5 -Q rand -n www.aparat.com -d 2+s -M h,d -A torst,redirect,ssl_err -o 1 -r 1+s -s 1+s -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeBadSumWrongSeqDisorder, "www.aparat.com", 5, true)
        },
        new()
        {
            Name = "آسیاتک و های‌وب (Asiatech / HiWeb / ParsOnline)",
            Description = "مناسب آسیاتک، های‌وب، پارس‌آنلاین و پیشگامان با BadSum و Disorder",
            EngineArguments = "-5 --wrong-chksum --reverse-frag -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 2:3:5+s -d 2+s -M h,d -A torst,redirect,ssl_err -r 1+s -f -1+s -t 6 -Q rand -n www.digikala.com -s 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeBadSumDisorder, "www.digikala.com", 6, true)
        },
        new()
        {
            Name = "مبین‌نت و زیتل (MobinNet / Zitel / TD-LTE)",
            Description = "مناسب شبکه‌های TD-LTE و رایتل با Fake TTL کوتاه و تفکیک معکوس",
            EngineArguments = "-5 --wrong-chksum --reverse-frag -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -f -1+s -t 4 -Q rand -n www.snapp.ir -d 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1:4:8+s -M h,d -A torst,redirect,ssl_err -r 1+s -o 1 -d 2+s -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeDomesticTtlDisorder, "www.snapp.ir", 4, true)
        },
        new()
        {
            Name = "SNI داخلی چندمرحله‌ای (Domestic SNI Cascade)",
            Description = "فریب چندمرحله‌ای با SNIهای داخلی اسنپ و آپارات برای اپراتورهای سخت‌گیر",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -f -1+s -t 6 -Q rand -n www.snapp.ir -s 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1:4:8+s -f -1+s -t 8 -Q rand -n www.aparat.com -M h,d -A torst,redirect,ssl_err -r 1+s -s 1+s -f -1+s -t 5 -Q rand -n www.digikala.com -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeDomesticTtlSplit, "www.digikala.com", 6, true)
        },
        new()
        {
            Name = "حالت معکوس تطبیقی (Adaptive Disorder)",
            Description = "تفکیک معکوس هسته با Wrong Checksum و جعل Cloudflare",
            EngineArguments = "-5 --wrong-chksum --reverse-frag -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -s 1+s -d 3+s -r 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1+s -f -1+s -t 6 -Q rand -n speed.cloudflare.com -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeBadSumDisorder, "speed.cloudflare.com", 6, true)
        },
        new()
        {
            Name = "تفکیک سبک با تأخیر کم (Low-Latency Split)",
            Description = "تفکیک دو‌تکه ساده و سریع برای شبکه‌های پایدارتر و گیمینگ",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -d 1+s -M h,d",
            KernelProfile = new(KernelDesyncMode.SimpleSplit, "www.arvancloud.ir", 5, true)
        },
        new()
        {
            Name = "حالت سنگین هسته (Fake + WrongSeq + DisOOB)",
            Description = "ترکیب کامل Fake BadSum + WrongSeq با DisOOB برای دور زدن بازرسی عمیق",
            EngineArguments = "-9 --fake-gen 10 --reverse-frag -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1+s -d 2+s -M h,d,r -A torst,redirect,ssl_err --fake -1+s --fake-sni speed.cloudflare.com --ttl 7 -A torst,redirect,ssl_err -q 1+s -r 1+s -o 1",
            KernelProfile = new(KernelDesyncMode.FakeBadSumWrongSeqSplit, "speed.cloudflare.com", 7, true)
        },
        new()
        {
            Name = "فریب CDN جهانی (Global CDN Fake SNI + OOB)",
            Description = "استفاده از SNIهای معتبر جهانی همراه با OOB و تفکیک رکورد TLS",
            EngineArguments = "-9 --fake-gen 10 -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --dns-addr 77.88.8.8 --dns-port 1253 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1+s -f -1+s -t 8 -Q rand -n www.google.com -A torst,redirect,ssl_err -r 1+s -s 1+s -f -1+s -t 10 -Q rand -n cdn.jsdelivr.net -M h,d -A torst,redirect,ssl_err -r 1+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeBadSumDisorder, "cdn.jsdelivr.net", 8, true)
        },
        new()
        {
            Name = "تکه‌سازی زمان‌دار Xray (SabaNet / Fiber)",
            Description = "تکه‌سازی زمان‌دار TLS ClientHello بدون نیاز به سرور VPN، ویژه صبانت، فیبر و ADSL",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = string.Empty,
            KernelProfile = new(KernelDesyncMode.TimedMicroSplit, "www.arvancloud.ir", 5, true),
            XrayFragment = new("tlshello", "10-20", "10-20")
        },
        new()
        {
            Name = "صبانت و فیبر (SabaNet / TLS-Minor + Multi-Split)",
            Description = "بهینه‌شده برای DPI صبانت، رسپینا و فیبر با TLS-Minor و تفکیک خودکار -L 3",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 3 -m 1 -r 1+s -s 1:3:2+s -M h,d -A torst,redirect,ssl_err -r 3+s -s 1+s -d 2+s -M h,d -A torst,redirect,ssl_err -m 1 -r 1+s -q 1+s -M h,d",
            KernelProfile = new(KernelDesyncMode.TimedMicroSplit, "www.arvancloud.ir", 5, true)
        },
        new()
        {
            Name = "میکرو‌فراگمنت عمیق Xray (Deep DPI / ADSL)",
            Description = "تکه‌سازی ۲ تا ۵ بایتی با فاصله زمانی بدون VPN برای شکست DPIهای هوشمند خانگی و همراه",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = string.Empty,
            KernelProfile = new(KernelDesyncMode.TimedMicroSplit, "www.aparat.com", 4, true),
            XrayFragment = new("1-3", "2-5", "2-6")
        },
        new()
        {
            Name = "فراگمنت آهسته Xray (SabaNet / TIC Strict)",
            Description = "تکه‌سازی آهسته با تاخیر ۱۵ تا ۳۰ میلی‌ثانیه ویژه محدودیت شدید صبانت و زیرساخت",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = string.Empty,
            KernelProfile = new(KernelDesyncMode.TimedMicroSplit, "www.digikala.com", 5, true),
            XrayFragment = new("tlshello", "5-12", "15-30")
        },
        new()
        {
            Name = "فیبر و پیشگامان (Fiber / Pishgaman / Fanava)",
            Description = "تفکیک رکورد ۳+s و جعل SNI دیجی‌کالا با -Q orig برای پیشگامان، فن‌آوا و فیبر",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 3 -r 3+s -s 1:4:4+s -M h,d -A torst,redirect,ssl_err -r 1+s -f -1+s -t 5 -Q orig -n www.digikala.com -s 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -d 1+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeDomesticTtlSplit, "www.digikala.com", 5, true)
        },
        new()
        {
            Name = "ADSL و رسپینا (Respina / Afranet / DisOOB)",
            Description = "ترکیب DisOOB، تفکیک چندبخشی و OOB خودتطبیق ویژه رسپینا، افرانت و ADSL",
            EngineArguments = "-5 --wrong-chksum --reverse-frag -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 3 -r 1+s -q 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1:2:6+s -d 2+s -M h,d -A torst,redirect,ssl_err -r 1+s -o 1 -e a -M h,d",
            KernelProfile = new(KernelDesyncMode.FakeBadSumDisorder, "www.snapp.ir", 5, true)
        },
        new()
        {
            Name = "موبایل و TD-LTE پیشرفته (Micro-TLSRec + TLS-Minor)",
            Description = "ترکیب TLS-Minor، تفکیک ریز ۲ بایتی و DisOOB ویژه سیم‌کارت و مودم‌های TD-LTE",
            EngineArguments = "-f 2 -e 2 --native-frag --frag-by-sni -q --port 2053 --port 2083 --port 2087 --port 2096 --port 8443 --blacklist active-list.txt",
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 1 -L 3 -m 1 -r 1+s -s 1:2:8+s -M h,d -A torst,ssl_err -r 1+s -q 1+s -M h,d -A torst,ssl_err -r 1+s -f -1+s -t 3 -Q orig -n www.aparat.com -s 1+s -M h,d",
            KernelProfile = new(KernelDesyncMode.TimedMicroSplit, "www.aparat.com", 3, true)
        },
        new()
        {
            Name = "پروکسی خالص (بدون درایور - Multi-Split)",
            Description = "حالت پشتیبان صرفاً پروکسی برای مرورگر و اپ‌های سازگار در صورت مشغول بودن درایور",
            EngineArguments = string.Empty,
            ProxyArguments = "-I 0.0.0.0 -K t,h -T 2 -L 1 -r 1+s -s 1+s -M h,d -A torst,redirect,ssl_err -r 1+s -s 1+s -d 3+s -M h,d -A torst,redirect,ssl_err -r 1+s -o 1 -M h,d",
            KernelProfile = new(KernelDesyncMode.Disabled, "www.arvancloud.ir", 5, false)
        }
    };

    public static IReadOnlyList<GamePreset> GamePresets { get; } = new List<GamePreset>
    {
        new(
            "steam",
            "Steam",
            "steam",
            new[] { "steam.exe" },
            new[] { "Steam" },
            new[] { "store.steampowered.com", "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com", "steamgames.com", "steam-chat.com", "api.steampowered.com", "media.steampowered.com", "avatars.steamstatic.com", "cdn.cloudflare.steamstatic.com", "steamusercontent.com", "valvesoftware.com" }
        ),
        new(
            "cs2",
            "Counter-Strike 2",
            "cs2",
            new[] { "cs2.exe", "csgo.exe" },
            new[] { "Counter-Strike Global Offensive", "Counter-Strike 2" },
            new[] { "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com", "counter-strike.net" },
            new[] { "730" }
        ),
        new(
            "dota2",
            "Dota 2",
            "dota2",
            new[] { "dota2.exe" },
            new[] { "dota 2 beta", "Dota 2" },
            new[] { "dota2.com", "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com" },
            new[] { "570" }
        ),
        new(
            "valorant",
            "Valorant / Riot Vanguard",
            "valorant",
            new[] { "VALORANT.exe", "VALORANT-Win64-Shipping.exe", "RiotClientServices.exe" },
            new[] { "VALORANT", "Riot Games" },
            new[] { "playvalorant.com", "valorant.com", "riotgames.com", "riotcdn.net", "auth.riotgames.com", "pvp.net", "clientconfig.rpg.riotgames.com", "rgpub.io", "riotclient.riotgames.com", "valorant.secure.dyn.riotcdn.net" }
        ),
        new(
            "lol",
            "League of Legends",
            "lol",
            new[] { "LeagueClient.exe", "League of Legends.exe" },
            new[] { "League of Legends" },
            new[] { "leagueoflegends.com", "riotgames.com", "riotcdn.net", "pvp.net", "auth.riotgames.com", "lolesports.com", "rgpub.io", "clientconfig.rpg.riotgames.com" }
        ),
        new(
            "epic",
            "Epic Games / Fortnite",
            "epic",
            new[] { "EpicGamesLauncher.exe", "EpicOnlineServicesHost.exe", "FortniteClient-Win64-Shipping.exe" },
            new[] { "Epic Games", "Fortnite" },
            new[] { "store.epicgames.com", "epicgames.com", "unrealengine.com", "account-public-service-prod03.ol.epicgames.com", "account-public-service-prod.ol.epicgames.com", "launcher-website-prod07.ol.epicgames.com", "launcher-public-service-prod06.ol.epicgames.com", "catalog-public-service-prod06.ol.epicgames.com", "content-download-prod.ol.epicgames.com", "epicgames-download1.akamaized.net", "fastly-download.epicgames.com", "egdownload.fastly-edge.com", "epicgamescdn.com", "ol.epicgames.com", "api.epicgames.dev", "fortnite.com", "epicgames.dev", "on.epicgames.com", "easy.ac", "eac-cdn.com" }
        ),
        new(
            "rocketleague",
            "Rocket League",
            "rocketleague",
            new[] { "RocketLeague.exe" },
            new[] { "rocketleague", "Rocket League" },
            new[] { "rocketleague.com", "psyonix.com", "epicgames.com", "ol.epicgames.com" },
            new[] { "252950" }
        ),
        new(
            "pubg",
            "PUBG: BATTLEGROUNDS",
            "pubg",
            new[] { "TslGame.exe", "ExecPubg.exe" },
            new[] { "PUBG", "TslGame" },
            new[] { "pubg.com", "krafton.com", "battlegrounds.com", "steampowered.com" },
            new[] { "578080" }
        ),
        new(
            "battlenet",
            "Battle.net / Call of Duty",
            "battlenet",
            new[] { "Battle.net.exe", "cod.exe", "ModernWarfare.exe" },
            new[] { "Battle.net", "Call of Duty" },
            new[] { "battle.net", "blizzard.com", "activision.com", "callofduty.com", "demonware.net", "blzddist1-a.akamaihd.net", "us.actual.battle.net", "eu.actual.battle.net" }
        ),
        new(
            "overwatch2",
            "Overwatch 2",
            "overwatch2",
            new[] { "Overwatch.exe" },
            new[] { "Overwatch" },
            new[] { "overwatch.com", "battle.net", "blizzard.com", "steampowered.com" },
            new[] { "2357570" }
        ),
        new(
            "ea",
            "EA App / Apex Legends",
            "ea",
            new[] { "EALauncher.exe", "EADesktop.exe", "Origin.exe", "r5apex.exe", "r5apex_dx12.exe" },
            new[] { "EA Desktop", "Electronic Arts", "Apex Legends", "Apex" },
            new[] { "ea.com", "accounts.ea.com", "origin.com", "respawn.com", "x.ea.com", "electronicarts.com", "tnt-ea.com", "battlefield.com", "origin-a.akamaihd.net", "eaassets-a.akamaihd.net" },
            new[] { "1172470" }
        ),
        new(
            "minecraft",
            "Minecraft",
            "minecraft",
            new[] { "Minecraft.exe", "MinecraftLauncher.exe" },
            new[] { ".minecraft", "Minecraft Launcher", "Minecraft" },
            new[] { "minecraft.net", "mojang.com", "sessionserver.mojang.com", "authserver.mojang.com", "api.minecraftservices.com", "textures.minecraft.net" }
        ),
        new(
            "curseforge",
            "CurseForge / Modrinth",
            "curseforge",
            new[] { "CurseForge.exe", "Modrinth App.exe" },
            new[] { "CurseForge", "Modrinth" },
            new[] { "curseforge.com", "modrinth.com", "minecraft.net", "mojang.com" }
        ),
        new(
            "roblox",
            "Roblox",
            "roblox",
            new[] { "RobloxPlayerBeta.exe", "RobloxPlayerLauncher.exe" },
            new[] { "Roblox" },
            new[] { "roblox.com", "rbxcdn.com", "apis.roblox.com", "auth.roblox.com", "clientsettings.roblox.com", "economy.roblox.com", "presence.roblox.com", "realtime.roblox.com", "games.roblox.com", "thumbnails.roblox.com" }
        ),
        new(
            "ubisoft",
            "Ubisoft Connect",
            "ubisoft",
            new[] { "UbisoftConnect.exe", "upc.exe" },
            new[] { "Ubisoft", "Ubisoft Game Launcher" },
            new[] { "ubisoft.com", "ubi.com", "uplay.com" }
        ),
        new(
            "r6s",
            "Rainbow Six Siege",
            "r6s",
            new[] { "RainbowSix.exe", "RainbowSix_BE.exe", "RainbowSix_Vulkan.exe" },
            new[] { "Tom Clancy's Rainbow Six Siege", "Rainbow Six Siege" },
            new[] { "rainbow6.com", "ubisoft.com", "ubi.com", "battleye.com" },
            new[] { "359550" }
        ),
        new(
            "rockstar",
            "Rockstar Games Launcher / GTA V",
            "rockstar",
            new[] { "LauncherPatcher.exe", "Launcher.exe", "RockstarService.exe", "SocialClubHelper.exe", "GTA5.exe", "GTA5_Enhanced.exe", "PlayGTAV.exe", "RDR2.exe" },
            new[] { "Rockstar Games", "Rockstar Games Launcher", "Social Club", "Grand Theft Auto V", "Red Dead Redemption 2" },
            new[] { "socialclub.rockstargames.com", "www.rockstargames.com", "rockstargames.com", "prod.ros.rockstargames.com", "rgl.rockstargames.com", "auth-prod.ros.rockstargames.com", "conductor-prod.ros.rockstargames.com", "patches.rockstargames.com", "gamedownloads.rockstargames.com", "gamedownloads-rockstargames-com.akamaized.net", "media-rockstargames-com.akamaized.net", "videos-rockstargames-com.akamaized.net", "cloud.rockstargames.com", "scui.rockstargames.com", "rsg.sc", "take2games.com" },
            new[] { "271590", "1174180" }
        ),
        new(
            "fivem",
            "FiveM / RedM",
            "fivem",
            new[] { "FiveM.exe", "RedM.exe", "CitizenFX.exe" },
            new[] { "FiveM", "RedM" },
            new[] { "fivem.net", "cfx.re", "rockstargames.com" }
        ),
        new(
            "hoyoverse",
            "Genshin Impact / HoYoverse",
            "hoyoverse",
            new[] { "GenshinImpact.exe", "HYP.exe" },
            new[] { "Genshin Impact", "HoYoPlay" },
            new[] { "hoyoverse.com", "mihoyo.com", "hoyolab.com" }
        ),
        new(
            "starrail",
            "Honkai: Star Rail",
            "starrail",
            new[] { "StarRail.exe" },
            new[] { "Star Rail", "Honkai Star Rail" },
            new[] { "starrail.com", "hoyoverse.com", "mihoyo.com", "hoyolab.com" }
        ),
        new(
            "wuwa",
            "Wuthering Waves",
            "wuwa",
            new[] { "Wuthering Waves.exe" },
            new[] { "Wuthering Waves" },
            new[] { "kurogames.com", "wutheringwaves.kurogames.com" }
        ),
        new(
            "warframe",
            "Warframe",
            "warframe",
            new[] { "Warframe.x64.exe", "Warframe.exe" },
            new[] { "Warframe" },
            new[] { "warframe.com", "digitalextremes.com" },
            new[] { "230410" }
        ),
        new(
            "dbd",
            "Dead by Daylight",
            "dbd",
            new[] { "DeadByDaylight-Win64-Shipping.exe", "DeadByDaylight.exe" },
            new[] { "Dead by Daylight" },
            new[] { "deadbydaylight.com", "bhvr.com", "easy.ac" },
            new[] { "381210" }
        ),
        new(
            "poe2",
            "Path of Exile 1 & 2",
            "poe2",
            new[] { "PathOfExile.exe", "PathOfExileSteam.exe", "PathOfExile_x64.exe", "PathOfExile2.exe" },
            new[] { "Path of Exile", "Path of Exile 2" },
            new[] { "pathofexile.com", "pathofexile2.com" },
            new[] { "2694490", "238960" }
        ),
        new(
            "faceit",
            "FACEIT",
            "faceit",
            new[] { "FACEIT.exe" },
            new[] { "FACEIT" },
            new[] { "faceit.com", "faceit-cdn.net" }
        ),
        new(
            "gog",
            "GOG Galaxy",
            "gog",
            new[] { "GalaxyClient.exe" },
            new[] { "GOG Galaxy" },
            new[] { "gog.com", "gogalaxy.com" }
        ),
        new(
            "xbox",
            "Xbox / Game Pass PC",
            "xbox",
            new[] { "XboxPcApp.exe" },
            new[] { "XboxGames", "Microsoft.GamingApp" },
            new[] { "xboxlive.com", "xbox.com", "playfabapi.com" }
        )
    };

    public static IReadOnlyList<QuickPlatformProfile> PlatformProfiles { get; } = new List<QuickPlatformProfile>
    {
        new("platform-steam", "Steam", new[] { "store.steampowered.com", "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com", "api.steampowered.com" }),
        new("platform-epic", "Epic Games", new[] { "store.epicgames.com", "epicgames.com", "unrealengine.com", "account-public-service-prod03.ol.epicgames.com", "launcher-website-prod07.ol.epicgames.com", "ol.epicgames.com", "easy.ac" }),
        new("platform-rockstar", "Rockstar Games", new[] { "socialclub.rockstargames.com", "rockstargames.com", "prod.ros.rockstargames.com", "rgl.rockstargames.com", "patches.rockstargames.com", "gamedownloads-rockstargames-com.akamaized.net", "rsg.sc" }),
        new("platform-riot", "Riot Games", new[] { "riotgames.com", "riotcdn.net", "auth.riotgames.com", "pvp.net" }),
        new("platform-ea", "EA", new[] { "ea.com", "accounts.ea.com", "origin.com", "x.ea.com" }),
        new("platform-ubisoft", "Ubisoft", new[] { "ubisoft.com", "connect.ubisoft.com", "ubi.com", "uplay.com" }),
        new("platform-battlenet", "Battle.net", new[] { "battle.net", "blizzard.com", "activision.com" }),
        new("platform-xbox", "Xbox", new[] { "xboxlive.com", "xbox.com", "playfabapi.com" })
    };

    public static IReadOnlyList<GamePreset> SocialPresets { get; } = new List<GamePreset>
    {
        new(
            "telegram",
            "Telegram",
            "telegram",
            new[] { "Telegram.exe", "Unigram.exe" },
            new[] { "Telegram Desktop", "Telegram" },
            new[]
            {
                "web.telegram.org", "webk.telegram.org", "webz.telegram.org", "weba.telegram.org",
                "telegram.org", "kws1.web.telegram.org", "kws2.web.telegram.org",
                "kws3.web.telegram.org", "kws4.web.telegram.org", "kws5.web.telegram.org",
                "kws1-1.web.telegram.org", "kws2-1.web.telegram.org", "kws3-1.web.telegram.org",
                "kws4-1.web.telegram.org", "kws5-1.web.telegram.org", "zws1.web.telegram.org",
                "zws2.web.telegram.org", "zws3.web.telegram.org", "zws4.web.telegram.org",
                "zws5.web.telegram.org", "zws1-1.web.telegram.org", "zws2-1.web.telegram.org",
                "zws3-1.web.telegram.org", "zws4-1.web.telegram.org", "zws5-1.web.telegram.org",
                "pluto.web.telegram.org", "pluto-1.web.telegram.org", "venus.web.telegram.org",
                "venus-1.web.telegram.org", "aurora.web.telegram.org", "aurora-1.web.telegram.org",
                "vesta.web.telegram.org", "vesta-1.web.telegram.org", "flora.web.telegram.org",
                "flora-1.web.telegram.org", "t.me", "telegram.me", "telesco.pe", "td.telegram.org",
                "cdn-telegram.org", "cdn1.cdn-telegram.org", "cdn4.cdn-telegram.org",
                "cdn5.cdn-telegram.org", "telegram-cdn.org", "cdn4.telegram-cdn.org",
                "cdn5.telegram-cdn.org", "api.telegram.org", "core.telegram.org",
                "desktop.telegram.org", "my.telegram.org", "updates.tdesktop.com",
                "telegra.ph", "tx.me", "tg.dev"
            }
        ),
        new(
            "whatsapp",
            "WhatsApp",
            "whatsapp",
            new[] { "WhatsApp.exe", "WhatsApp.Root.exe" },
            new[] { "WhatsApp" },
            new[]
            {
                "web.whatsapp.com", "whatsapp.com", "www.whatsapp.com", "whatsapp.net",
                "static.whatsapp.net", "media.whatsapp.net", "wa.me", "v.whatsapp.net",
                "w1.web.whatsapp.com", "w2.web.whatsapp.com", "w3.web.whatsapp.com",
                "w4.web.whatsapp.com", "w5.web.whatsapp.com", "w6.web.whatsapp.com",
                "w7.web.whatsapp.com", "w8.web.whatsapp.com", "dyn.web.whatsapp.com",
                "mmg.whatsapp.net", "mmx-ds.cdn.whatsapp.net", "g.whatsapp.net",
                "dit.whatsapp.net", "pps.whatsapp.net", "crashlogs.whatsapp.net",
                "c.whatsapp.net", "s.whatsapp.net", "f.whatsapp.net",
                "e1.whatsapp.net", "e2.whatsapp.net", "e3.whatsapp.net", "e4.whatsapp.net",
                "e5.whatsapp.net", "e6.whatsapp.net", "e7.whatsapp.net", "e8.whatsapp.net",
                "static.xx.fbcdn.net", "api.whatsapp.com", "chat.whatsapp.com", "call.whatsapp.com", "faq.whatsapp.com"
            }
        ),
        new(
            "instagram",
            "Instagram",
            "instagram",
            new[] { "Instagram.exe" },
            new[] { "Instagram" },
            new[]
            {
                "www.instagram.com", "instagram.com", "i.instagram.com", "b.i.instagram.com",
                "api.instagram.com", "gateway.instagram.com", "static.cdninstagram.com",
                "cdninstagram.com", "scontent.cdninstagram.com", "graph.instagram.com",
                "edge-chat.instagram.com", "lookaside.instagram.com",
                "instagram.c10r.facebook.com", "chat-e2ee.facebook.com", "mqtt-mini.facebook.com",
                "rupload.facebook.com", "graph.facebook.com", "fbsbx.com",
                "z-p42-chat-e2ee-ig.facebook.com", "fbcdn.net", "scontent.xx.fbcdn.net",
                "connect.facebook.net", "www.threads.net", "threads.net", "threads.com"
            }
        ),
        new(
            "youtube",
            "YouTube",
            "youtube",
            Array.Empty<string>(),
            new[] { "YouTube" },
            new[]
            {
                "www.youtube.com", "youtube.com", "m.youtube.com", "music.youtube.com",
                "studio.youtube.com", "tv.youtube.com", "s.youtube.com", "accounts.youtube.com",
                "consent.youtube.com", "youtu.be", "i.ytimg.com", "i9.ytimg.com",
                "s.ytimg.com", "ytimg.com", "yt3.ggpht.com", "yt4.ggpht.com",
                "ggpht.com", "googlevideo.com", "youtubei.googleapis.com",
                "youtube.googleapis.com", "suggestqueries-clients6.youtube.com",
                "youtube-nocookie.com", "www.youtube-nocookie.com",
                "lh3.googleusercontent.com", "googleusercontent.com", "jnn-pa.googleapis.com", "gvt1.com"
            }
        ),
        new(
            "twitter",
            "X / Twitter",
            "twitter",
            Array.Empty<string>(),
            new[] { "Twitter", "X" },
            new[]
            {
                "x.com", "www.x.com", "twitter.com", "www.twitter.com", "api.x.com",
                "api.twitter.com", "abs.twimg.com", "abs-0.twimg.com", "pbs.twimg.com",
                "video.twimg.com", "ton.twimg.com", "twimg.com", "t.co",
                "mobile.x.com", "mobile.twitter.com", "tweetdeck.twitter.com", "pro.x.com"
            }
        ),
        new(
            "twitch",
            "Twitch",
            "twitch",
            new[] { "Twitch.exe" },
            new[] { "Twitch" },
            new[]
            {
                "www.twitch.tv", "twitch.tv", "gql.twitch.tv", "api.twitch.tv",
                "id.twitch.tv", "passport.twitch.tv", "static-cdn.jtvnw.net",
                "jtvnw.net", "ttvnw.net", "twitchcdn.net", "usher.ttvnw.net",
                "irc-ws.chat.twitch.tv", "pubsub-edge.twitch.tv", "hermes.twitch.tv",
                "assets.twitch.tv", "clips.twitch.tv", "clips-media-assets2.twitch.tv",
                "vod-secure.twitch.tv"
            }
        ),
        new(
            "spotify",
            "Spotify",
            "spotify",
            new[] { "Spotify.exe", "SpotifyLauncher.exe" },
            new[] { "Spotify" },
            new[]
            {
                "open.spotify.com", "spotify.com", "www.spotify.com", "api.spotify.com",
                "api-partner.spotify.com", "accounts.spotify.com", "spclient.wg.spotify.com",
                "gew1-spclient.spotify.com", "gae2-spclient.spotify.com", "guc3-spclient.spotify.com",
                "gew4-spclient.spotify.com", "ap.spotify.com", "resolve.spotify.com",
                "apresolve.spotify.com", "login5.spotify.com", "clienttoken.spotify.com",
                "dealer.spotify.com", "gew1-dealer.spotify.com", "guc3-dealer.spotify.com",
                "gae2-dealer.spotify.com", "gew4-dealer.spotify.com", "xpui.app.spotify.com",
                "i.scdn.co", "image-cdn-ak.spotifycdn.com", "image-cdn-fa.spotifycdn.com",
                "mosaic.scdn.co", "pickasso.spotifycdn.com", "seed-mix-image.spotifycdn.com",
                "seeded-session-images.scdn.co", "thisis-images.scdn.co", "daily-mix.scdn.co",
                "newjams-images.scdn.co", "lineup-images.scdn.co", "charts-images.scdn.co",
                "wrapped-images.spotifycdn.com", "profile-images.scdn.co", "misc.scdn.co",
                "canvaz.scdn.co", "encore.scdn.co", "open.spotifycdn.com",
                "lexicon-assets.spotifycdn.com", "content-tooling.spotifycdn.com",
                "t.scdn.co", "p.scdn.co", "pl.scdn.co", "heads-fa.scdn.co", "heads-ak.scdn.co",
                "heads-ak-spotify-com.akamaized.net", "heads-fa-tls13.spotifycdn.com",
                "audio-fa.scdn.co", "audio4-fa.scdn.co", "audio-ak.scdn.co",
                "audio-gm-off.spotifycdn.com", "audio-fa-tls13.spotifycdn.com",
                "audio-akp-bbr-spotify-com.akamaized.net",
                "audio-ak-spotify-com.akamaized.net", "audio4-ak-spotify-com.akamaized.net",
                "scdn.co", "spotifycdn.com", "spoti.fi"
            }
        ),
        new(
            "soundcloud",
            "SoundCloud",
            "soundcloud",
            Array.Empty<string>(),
            new[] { "SoundCloud" },
            new[]
            {
                "soundcloud.com", "www.soundcloud.com", "w.soundcloud.com", "m.soundcloud.com",
                "api.soundcloud.com", "api-v2.soundcloud.com", "sndcdn.com",
                "i1.sndcdn.com", "a1.sndcdn.com", "a-v2.sndcdn.com",
                "cf-hls-media.sndcdn.com", "cf-media.sndcdn.com", "playback.sndcdn.com"
            }
        ),
        new(
            "reddit",
            "Reddit",
            "reddit",
            Array.Empty<string>(),
            new[] { "Reddit" },
            new[]
            {
                "www.reddit.com", "reddit.com", "sh.reddit.com", "new.reddit.com",
                "old.reddit.com", "oauth.reddit.com", "gateway.reddit.com",
                "gql.reddit.com", "gql-fed.reddit.com", "redd.it",
                "redditstatic.com", "www.redditstatic.com", "redditmedia.com",
                "styles.redditmedia.com", "i.redd.it", "v.redd.it",
                "preview.redd.it", "external-preview.redd.it", "thumbs.redditmedia.com"
            }
        ),
        new(
            "threads",
            "Threads",
            "threads",
            Array.Empty<string>(),
            new[] { "Threads" },
            new[]
            {
                "www.threads.net", "threads.net", "www.threads.com", "threads.com",
                "static.cdninstagram.com", "scontent.cdninstagram.com", "cdninstagram.com"
            }
        ),
        new(
            "pinterest",
            "Pinterest",
            "pinterest",
            Array.Empty<string>(),
            new[] { "Pinterest" },
            new[]
            {
                "www.pinterest.com", "pinterest.com", "i.pinimg.com", "v.pinimg.com",
                "s.pinimg.com", "pinimg.com", "assets.pinterest.com", "api.pinterest.com", "pin.it"
            }
        ),
        new(
            "tiktok",
            "TikTok",
            "tiktok",
            new[] { "TikTok.exe" },
            new[] { "TikTok" },
            new[]
            {
                "www.tiktok.com", "tiktok.com", "m.tiktok.com", "vm.tiktok.com",
                "vt.tiktok.com", "tiktokcdn.com", "tiktokv.com", "api.tiktokv.com",
                "v16-webapp-prime.tiktok.com", "p16-sign-sg.tiktokcdn.com",
                "ttwstatic.com", "musical.ly"
            }
        ),
        new(
            "kick",
            "Kick",
            "kick",
            Array.Empty<string>(),
            new[] { "Kick" },
            new[]
            {
                "kick.com", "www.kick.com", "player.kick.com", "files.kick.com",
                "stream.kick.com", "ws-us2.pusher.com", "edge.ivschannels.net"
            }
        ),
        new(
            "teamspeak",
            "TeamSpeak",
            "teamspeak",
            new[] { "ts3client_win64.exe", "ts3client_win32.exe", "TeamSpeak.exe" },
            new[] { "TeamSpeak 3 Client", "TeamSpeak" },
            new[] { "teamspeak.com", "www.teamspeak.com", "myteamspeak.com", "api.myteamspeak.com", "teamspeak.org" }
        ),
        new(
            "facebook",
            "Facebook / Messenger",
            "facebook",
            new[] { "Messenger.exe" },
            new[] { "Messenger", "Facebook" },
            new[]
            {
                "www.facebook.com", "facebook.com", "m.facebook.com", "graph.facebook.com", "www.messenger.com",
                "messenger.com", "edge-chat.messenger.com", "fbcdn.net", "fbsbx.com",
                "connect.facebook.net", "static.xx.fbcdn.net"
            }
        ),
        new(
            "chatgpt",
            "ChatGPT / OpenAI",
            "chatgpt",
            new[] { "ChatGPT.exe" },
            new[] { "ChatGPT", "OpenAI" },
            new[]
            {
                "chatgpt.com", "www.chatgpt.com", "openai.com", "www.openai.com",
                "api.openai.com", "platform.openai.com", "auth.openai.com", "auth0.openai.com",
                "cdn.oaistatic.com", "oaistatic.com", "oaiusercontent.com", "sora.com",
                "ab.chatgpt.com", "realtime.chatgpt.com", "ios.chat.openai.com"
            }
        ),
        new(
            "gemini",
            "Google Gemini / AI Studio",
            "gemini",
            Array.Empty<string>(),
            new[] { "Gemini", "AI Studio" },
            new[]
            {
                "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com",
                "makersuite.google.com", "notebooklm.google.com", "ai.google.dev",
                "alkalimakersuite-pa.clients6.google.com", "proactivebackend-pa.googleapis.com",
                "signaler-pa.clients6.google.com", "bard.google.com"
            }
        ),
        new(
            "claude",
            "Claude / Anthropic",
            "claude",
            new[] { "Claude.exe" },
            new[] { "Claude", "Anthropic" },
            new[]
            {
                "claude.ai", "www.claude.ai", "anthropic.com", "www.anthropic.com",
                "api.anthropic.com", "console.anthropic.com", "statsig.anthropic.com",
                "docs.anthropic.com", "claudeusercontent.com"
            }
        ),
        new(
            "devapis",
            "GitHub / Copilot / Dev APIs",
            "devapis",
            new[] { "Code.exe", "Cursor.exe" },
            new[] { "GitHub Desktop", "Microsoft VS Code", "Cursor" },
            new[]
            {
                "github.com", "api.github.com", "raw.githubusercontent.com", "objects.githubusercontent.com",
                "githubassets.com", "copilot-proxy.githubusercontent.com", "api.githubcopilot.com",
                "gitlab.com", "huggingface.co", "cdn-lfs.huggingface.co",
                "registry-1.docker.io", "auth.docker.io", "docker.io", "docker.com", "ghcr.io",
                "registry.npmjs.org", "npmjs.org", "pypi.org", "files.pythonhosted.org",
                "cursor.sh", "cursor.com", "api2.cursor.sh", "developers.google.com", "marketplace.visualstudio.com"
            }
        )
    };

    public static IReadOnlyList<QuickPlatformProfile> SocialPlatformProfiles { get; } = new List<QuickPlatformProfile>
    {
        new("platform-telegram", "Telegram", new[] { "web.telegram.org", "telegram.org", "kws2.web.telegram.org", "venus.web.telegram.org", "t.me", "telegram.me", "cdn-telegram.org" }),
        new("platform-whatsapp", "WhatsApp", new[] { "web.whatsapp.com", "whatsapp.com", "whatsapp.net", "mmg.whatsapp.net", "wa.me" }),
        new("platform-instagram", "Instagram", new[] { "www.instagram.com", "instagram.com", "cdninstagram.com", "scontent.cdninstagram.com", "i.instagram.com" }),
        new("platform-youtube", "YouTube", new[] { "www.youtube.com", "youtube.com", "youtu.be", "ytimg.com", "ggpht.com", "googlevideo.com" }),
        new("platform-twitter", "X / Twitter", new[] { "x.com", "twitter.com", "api.x.com", "pbs.twimg.com", "video.twimg.com", "twimg.com" }),
        new("platform-twitch", "Twitch", new[] { "www.twitch.tv", "twitch.tv", "gql.twitch.tv", "jtvnw.net", "usher.ttvnw.net" }),
        new("platform-spotify", "Spotify", new[] { "open.spotify.com", "spotify.com", "api-partner.spotify.com", "api.spotify.com", "i.scdn.co", "image-cdn-ak.spotifycdn.com", "image-cdn-fa.spotifycdn.com", "mosaic.scdn.co", "pickasso.spotifycdn.com", "scdn.co", "spotifycdn.com" }),
        new("platform-reddit", "Reddit", new[] { "www.reddit.com", "reddit.com", "redd.it", "redditmedia.com", "preview.redd.it" }),
        new("platform-openai", "OpenAI / ChatGPT", new[] { "chatgpt.com", "openai.com", "api.openai.com", "auth.openai.com", "oaistatic.com", "oaiusercontent.com" }),
        new("platform-gemini", "Google AI / Gemini", new[] { "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com", "ai.google.dev" }),
        new("platform-claude", "Claude / Anthropic", new[] { "claude.ai", "anthropic.com", "api.anthropic.com", "console.anthropic.com" }),
        new("platform-devapis", "GitHub / Dev APIs", new[] { "github.com", "api.github.com", "api.githubcopilot.com", "huggingface.co", "registry-1.docker.io", "registry.npmjs.org", "pypi.org" })
    };

    public static IReadOnlyList<(string Label, string Hex)> EmojiSkinPresets { get; } = new List<(string Label, string Hex)>
    {
        ("سفید (اصلی)", "#FFFFFF"),
        ("زرد ایموجی", "#FFCC4D"),
        ("روشن", "#FADCBF"),
        ("گندمی", "#E6B88A"),
        ("برنزه", "#C68E5D"),
        ("سبزه", "#8D5524"),
        ("تیره", "#5C381A")
    };

    public static GamePreset? FindPresetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return GamePresets.FirstOrDefault(p => string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static GamePreset? FindSocialPresetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return SocialPresets.FirstOrDefault(p => string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static GamePreset? FindPresetBySteamAppId(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return null;
        }

        string trimmed = appId.Trim();
        foreach (var preset in GamePresets)
        {
            if (preset.SteamAppIds != null && preset.SteamAppIds.Any(id => string.Equals(id, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return preset;
            }
        }

        return null;
    }
}
