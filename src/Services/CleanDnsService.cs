using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Beshkan.Services
{
    public sealed class CleanDnsService : IDisposable
    {
        private static readonly string[] DiscordEdgeDomains = new[]
        {
            "discord.com",
            "discord.gg",
            "discordapp.com",
            "latency.discord.media",
            "discord.media",
            "discordcdn.com",
            "discord.co",
            "discord.gift",
            "discord.new",
            "discord.design",
            "discord.dev",
            "discordstatus.com",
            "dis.gd",
            "inv.wtf",
            "discordsays.com",
            "media.discordapp.net",
            "media-b1.discordapp.net",
            "media-b2.discordapp.net",
            "cdn-b1.discordapp.com",
            "cdn-b2.discordapp.com",
            "images-ext-1.discordapp.net",
            "images-ext-2.discordapp.net",
            "router.discordapp.net"
        };

        private static readonly string[] DiscordStaticDomains = new[]
        {
            "static.discord.com"
        };

        private static readonly string[] DiscordStaticEdgeDomains = new[]
        {
            "static-edge.discord.com"
        };

        private static readonly string[] DiscordUpdaterGcpDomains = new[]
        {
            "dl2.discordapp.net",
            "stable.dl2.discordapp.net"
        };

        private static readonly string[] DiscordLegacyDlDomains = new[]
        {
            "dl.discordapp.net"
        };

        private static readonly string[] EpicWebDomains = new[]
        {
            "store.epicgames.com",
            "epicgames.com",
            "unrealengine.com",
            "launcher-website-prod07.ol.epicgames.com"
        };

        private static readonly string[] RockstarSocialDomains = new[]
        {
            "socialclub.rockstargames.com",
            "rgl.rockstargames.com",
            "scui.rockstargames.com"
        };

        private static readonly string[] RockstarRosDomains = new[]
        {
            "prod.ros.rockstargames.com",
            "auth-prod.ros.rockstargames.com",
            "conductor-prod.ros.rockstargames.com"
        };

        private static readonly string[] RockstarDownloadDomains = new[]
        {
            "gamedownloads-rockstargames-com.akamaized.net",
            "media-rockstargames-com.akamaized.net",
            "videos-rockstargames-com.akamaized.net"
        };

        private static readonly string[] WhatsAppDomains = new[]
        {
            "whatsapp.com",
            "whatsapp.net"
        };

        private static readonly string[] InstagramDomains = new[]
        {
            "instagram.com",
            "cdninstagram.com",
            "threads.net",
            "threads.com"
        };

        private static readonly string[] TelegramDc13Domains = new[]
        {
            "pluto.web.telegram.org",
            "pluto-1.web.telegram.org",
            "aurora.web.telegram.org",
            "aurora-1.web.telegram.org"
        };

        private static readonly string[] TelegramKws13Domains = new[]
        {
            "kws1.web.telegram.org",
            "kws1-1.web.telegram.org",
            "kws3.web.telegram.org",
            "kws3-1.web.telegram.org",
            "zws1.web.telegram.org",
            "zws1-1.web.telegram.org",
            "zws3.web.telegram.org",
            "zws3-1.web.telegram.org"
        };

        private static readonly string[] TelegramDc5Domains = new[]
        {
            "flora.web.telegram.org",
            "flora-1.web.telegram.org"
        };

        private static readonly string[] TelegramKws5Domains = new[]
        {
            "kws5.web.telegram.org",
            "kws5-1.web.telegram.org",
            "zws5.web.telegram.org",
            "zws5-1.web.telegram.org"
        };

        private static readonly string[] TelegramCdn1Domains = new[]
        {
            "cdn1.cdn-telegram.org"
        };

        private static readonly string[] TelegramCdn4Domains = new[]
        {
            "cdn4.cdn-telegram.org",
            "cdn4.telegram-cdn.org"
        };

        private static readonly string[] TelegramCdn5Domains = new[]
        {
            "cdn5.cdn-telegram.org",
            "cdn5.telegram-cdn.org"
        };

        private static readonly string[] TelegramApiDomains = new[]
        {
            "api.telegram.org"
        };

        private static readonly string[] TelegramTelegraphDomains = new[]
        {
            "telegra.ph"
        };

        private static readonly string[] TelegramDomains = new[]
        {
            "telegram.org",
            "t.me",
            "telegram.me",
            "telesco.pe",
            "cdn-telegram.org",
            "telegram-cdn.org",
            "tx.me"
        };

        private static readonly string[] YouTubeDomains = new[]
        {
            "youtube.com",
            "youtu.be",
            "ytimg.com",
            "ggpht.com",
            "googlevideo.com",
            "googleusercontent.com",
            "youtubei.googleapis.com",
            "youtube.googleapis.com",
            "youtube-nocookie.com",
            "gvt1.com"
        };

        private static readonly string[] SteamDomains = new[]
        {
            "store.steampowered.com",
            "steampowered.com",
            "steamcommunity.com",
            "steamstatic.com",
            "steamcontent.com",
            "steamgames.com",
            "steamusercontent.com"
        };

        private static readonly string[] RobloxDomains = new[]
        {
            "roblox.com",
            "rbxcdn.com"
        };

        private static readonly string[] TwitterCdnDomains = new[]
        {
            "pbs.twimg.com",
            "abs.twimg.com",
            "abs-0.twimg.com",
            "video.twimg.com",
            "ton.twimg.com",
            "twimg.com"
        };

        private static readonly string[] TwitterDomains = new[]
        {
            "x.com",
            "twitter.com",
            "t.co"
        };

        private static readonly string[] TwitchUsherDomains = new[]
        {
            "usher.ttvnw.net"
        };

        private static readonly string[] TwitchDomains = new[]
        {
            "twitch.tv",
            "jtvnw.net",
            "twitchcdn.net",
            "ttvnw.net"
        };

        private static readonly string[] SpotifyApiDomains = new[]
        {
            "api.spotify.com",
            "api-partner.spotify.com",
            "spclient.wg.spotify.com",
            "gew1-spclient.spotify.com",
            "gae2-spclient.spotify.com",
            "guc3-spclient.spotify.com",
            "apresolve.spotify.com",
            "login5.spotify.com",
            "clienttoken.spotify.com",
            "dealer.spotify.com",
            "gew1-dealer.spotify.com"
        };

        private static readonly string[] SpotifyImageFastlyDomains = new[]
        {
            "i.scdn.co",
            "mosaic.scdn.co",
            "daily-mix.scdn.co",
            "newjams-images.scdn.co",
            "audio-fa.scdn.co",
            "audio4-fa.scdn.co"
        };

        private static readonly string[] SpotifyImageFastlyCdnDomains = new[]
        {
            "image-cdn-fa.spotifycdn.com",
            "pickasso.spotifycdn.com",
            "seed-mix-image.spotifycdn.com",
            "wrapped-images.spotifycdn.com",
            "lexicon-assets.spotifycdn.com",
            "content-tooling.spotifycdn.com"
        };

        private static readonly string[] SpotifyOpenCdnDomains = new[]
        {
            "open.spotifycdn.com"
        };

        private static readonly string[] SpotifyHeadsFastlyDomains = new[]
        {
            "heads-fa.scdn.co"
        };

        private static readonly string[] SpotifyImageAkamaiDomains = new[]
        {
            "image-cdn-ak.spotifycdn.com",
            "seeded-session-images.scdn.co",
            "thisis-images.scdn.co",
            "lineup-images.scdn.co",
            "charts-images.scdn.co",
            "canvaz.scdn.co",
            "encore.scdn.co",
            "misc.scdn.co",
            "profile-images.scdn.co",
            "t.scdn.co",
            "p.scdn.co",
            "pl.scdn.co",
            "heads-ak.scdn.co",
            "audio-ak.scdn.co",
            "audio-ak-spotify-com.akamaized.net",
            "audio4-ak-spotify-com.akamaized.net",
            "scdn.co",
            "spotifycdn.com"
        };

        private static readonly string[] SpotifyWebDomains = new[]
        {
            "open.spotify.com",
            "spotify.com",
            "accounts.spotify.com",
            "spoti.fi"
        };

        private static readonly string[] SoundCloudDomains = new[]
        {
            "soundcloud.com",
            "sndcdn.com"
        };

        private static readonly string[] PinterestCdnDomains = new[]
        {
            "i.pinimg.com",
            "v.pinimg.com",
            "s.pinimg.com",
            "pinimg.com"
        };

        private static readonly string[] PinterestWebDomains = new[]
        {
            "pinterest.com"
        };

        private static readonly string[] RedditDomains = new[]
        {
            "reddit.com",
            "redd.it",
            "redditstatic.com",
            "redditmedia.com"
        };

        private static readonly string[] FacebookDomains = new[]
        {
            "facebook.com",
            "messenger.com",
            "fbcdn.net",
            "fbsbx.com"
        };

        private static readonly string[] DiscordCloudflareEdgeIps = new[]
        {
            "162.159.135.232",
            "162.159.136.232",
            "162.159.137.232",
            "162.159.138.232"
        };

        private static readonly string[] DiscordStaticIps = new[]
        {
            "34.54.86.23"
        };

        private static readonly string[] DiscordStaticEdgeIps = new[]
        {
            "34.126.224.98"
        };

        private static readonly string[] DiscordUpdaterGcpIps = new[]
        {
            "34.126.226.51"
        };

        private static readonly string[] DiscordLegacyDlIps = new[]
        {
            "104.18.48.115",
            "104.18.52.172"
        };

        private static readonly string[] EpicWebIps = new[]
        {
            "104.18.2.64",
            "104.18.3.64",
            "104.18.12.27",
            "104.18.13.27"
        };

        private static readonly string[] RockstarSocialIps = new[]
        {
            "104.255.105.71",
            "104.255.105.53"
        };

        private static readonly string[] RockstarRosIps = new[]
        {
            "192.81.241.100"
        };

        private static readonly string[] RockstarDownloadIps = new[]
        {
            "92.122.101.34",
            "195.175.183.56"
        };

        private static readonly string[] WhatsAppIps = new[]
        {
            "57.144.245.32",
            "185.60.218.53",
            "57.144.249.32"
        };

        private static readonly string[] InstagramIps = new[]
        {
            "57.144.248.34",
            "157.240.9.174",
            "57.144.248.192",
            "157.240.9.52"
        };

        private static readonly string[] TelegramDc13Ips = new[]
        {
            "149.154.175.209"
        };

        private static readonly string[] TelegramKws13Ips = new[]
        {
            "149.154.174.100"
        };

        private static readonly string[] TelegramDc5Ips = new[]
        {
            "149.154.170.96"
        };

        private static readonly string[] TelegramKws5Ips = new[]
        {
            "149.154.170.100"
        };

        private static readonly string[] TelegramCdn1Ips = new[]
        {
            "149.154.175.204",
            "149.154.175.205"
        };

        private static readonly string[] TelegramCdn4Ips = new[]
        {
            "149.154.165.137",
            "149.154.164.25"
        };

        private static readonly string[] TelegramCdn5Ips = new[]
        {
            "149.154.171.237",
            "149.154.171.236"
        };

        private static readonly string[] TelegramApiIps = new[]
        {
            "149.154.166.110"
        };

        private static readonly string[] TelegramTelegraphIps = new[]
        {
            "149.154.164.13"
        };

        private static readonly string[] TelegramIps = new[]
        {
            "149.154.167.99"
        };

        private static readonly string[] YouTubeIps = new[]
        {
            "142.251.153.4",
            "142.251.152.4",
            "142.251.151.4",
            "172.217.171.78",
            "142.250.185.14",
            "142.250.186.46",
            "172.217.168.14"
        };

        private static readonly string[] SteamIps = new[]
        {
            "23.214.122.40",
            "23.214.122.41",
            "104.96.143.153",
            "155.133.248.100"
        };

        private static readonly string[] RobloxIps = new[]
        {
            "128.116.102.3",
            "128.116.114.3",
            "128.116.127.3"
        };

        private static readonly string[] TwitterCdnIps = new[]
        {
            "146.75.120.159",
            "146.75.116.159",
            "146.75.116.158"
        };

        private static readonly string[] TwitterIps = new[]
        {
            "172.66.0.227",
            "162.159.140.229"
        };

        private static readonly string[] TwitchUsherIps = new[]
        {
            "18.239.255.57",
            "18.239.255.5",
            "18.239.255.9"
        };

        private static readonly string[] TwitchIps = new[]
        {
            "151.101.2.214",
            "151.101.66.214",
            "151.101.130.214",
            "146.75.118.214"
        };

        private static readonly string[] SpotifyWebIps = new[]
        {
            "151.101.3.42",
            "151.101.67.42",
            "151.101.131.42",
            "151.101.195.42"
        };

        private static readonly string[] SpotifyImageFastlyIps = new[]
        {
            "199.232.210.248",
            "199.232.214.248"
        };

        private static readonly string[] SpotifyImageFastlyCdnIps = new[]
        {
            "199.232.210.250",
            "199.232.214.250"
        };

        private static readonly string[] SpotifyOpenCdnIps = new[]
        {
            "199.232.210.251",
            "199.232.214.251"
        };

        private static readonly string[] SpotifyHeadsFastlyIps = new[]
        {
            "151.101.2.248",
            "151.101.66.248",
            "151.101.130.248",
            "151.101.194.248"
        };

        private static readonly string[] SpotifyImageAkamaiIps = new[]
        {
            "23.216.77.146",
            "23.216.77.161",
            "23.216.77.180",
            "23.216.77.153"
        };

        private static readonly string[] SpotifyApiIps = new[]
        {
            "35.186.224.24"
        };

        private static readonly string[] SoundCloudIps = new[]
        {
            "18.66.112.74",
            "18.66.112.53",
            "52.84.150.57"
        };

        private static readonly string[] PinterestCdnIps = new[]
        {
            "2.20.134.201",
            "2.20.134.208"
        };

        private static readonly string[] PinterestWebIps = new[]
        {
            "151.101.0.84",
            "151.101.64.84"
        };

        private static readonly string[] RedditIps = new[]
        {
            "151.101.1.140",
            "151.101.65.140",
            "146.75.117.140"
        };

        private static readonly IPEndPoint[] NonStandardUdpDnsEndpoints = new[]
        {
            new IPEndPoint(IPAddress.Parse("208.67.220.220"), 443),
            new IPEndPoint(IPAddress.Parse("208.67.222.222"), 443),
            new IPEndPoint(IPAddress.Parse("77.88.8.8"), 1253),
            new IPEndPoint(IPAddress.Parse("77.88.8.1"), 1253),
            new IPEndPoint(IPAddress.Parse("208.67.222.222"), 5353),
            new IPEndPoint(IPAddress.Parse("208.67.220.220"), 5353),
            new IPEndPoint(IPAddress.Parse("94.140.14.14"), 5353)
        };

        private static readonly IPEndPoint[] StandardUdpDnsFallbackEndpoints = new[]
        {
            new IPEndPoint(IPAddress.Parse("1.1.1.1"), 53),
            new IPEndPoint(IPAddress.Parse("8.8.8.8"), 53),
            new IPEndPoint(IPAddress.Parse("9.9.9.9"), 53)
        };

        private static readonly IPEndPoint[] StandardUdpDnsEndpoints = new[]
        {
            new IPEndPoint(IPAddress.Parse("1.1.1.1"), 53),
            new IPEndPoint(IPAddress.Parse("8.8.8.8"), 53),
            new IPEndPoint(IPAddress.Parse("1.0.0.1"), 53),
            new IPEndPoint(IPAddress.Parse("8.8.4.4"), 53),
            new IPEndPoint(IPAddress.Parse("9.9.9.9"), 53)
        };

        private static readonly IPEndPoint[] PublicTcpDnsEndpoints = new[]
        {
            new IPEndPoint(IPAddress.Parse("208.67.220.220"), 5353),
            new IPEndPoint(IPAddress.Parse("94.140.14.14"), 5353),
            new IPEndPoint(IPAddress.Parse("208.67.222.222"), 5353),
            new IPEndPoint(IPAddress.Parse("77.88.8.8"), 1253),
            new IPEndPoint(IPAddress.Parse("77.88.8.1"), 1253),
            new IPEndPoint(IPAddress.Parse("1.1.1.1"), 53),
            new IPEndPoint(IPAddress.Parse("8.8.8.8"), 53)
        };

        private static readonly string[] DohEndpoints = new[]
        {
            "https://1.1.1.1/dns-query",
            "https://1.0.0.1/dns-query",
            "https://8.8.8.8/dns-query",
            "https://8.8.4.4/dns-query",
            "https://9.9.9.9/dns-query",
            "https://94.140.14.14/dns-query",
            "https://dns.google/dns-query",
            "https://dns.adguard-dns.com/dns-query",
            "https://doh.dns.sb/dns-query",
            "https://dns.quad9.net/dns-query",
            "https://freedns.controld.com/p0"
        };

        private static readonly IPEndPoint[] GamingAntiSanctionEndpoints = new[]
        {
            new IPEndPoint(IPAddress.Parse("78.157.42.100"), 53),
            new IPEndPoint(IPAddress.Parse("78.157.42.101"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.10"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.11"), 53),
            new IPEndPoint(IPAddress.Parse("94.103.125.157"), 53),
            new IPEndPoint(IPAddress.Parse("94.103.125.158"), 53),
            new IPEndPoint(IPAddress.Parse("91.92.255.160"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.202"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.102"), 53),
            new IPEndPoint(IPAddress.Parse("178.22.122.100"), 53),
            new IPEndPoint(IPAddress.Parse("185.51.200.2"), 53),
            new IPEndPoint(IPAddress.Parse("185.55.226.26"), 53),
            new IPEndPoint(IPAddress.Parse("185.55.225.25"), 53),
            new IPEndPoint(IPAddress.Parse("85.15.1.14"), 53),
            new IPEndPoint(IPAddress.Parse("85.15.1.15"), 53)
        };

        private static readonly IPEndPoint[] GeneralAntiSanctionEndpoints = new[]
        {
            new IPEndPoint(IPAddress.Parse("10.202.10.202"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.102"), 53),
            new IPEndPoint(IPAddress.Parse("178.22.122.100"), 53),
            new IPEndPoint(IPAddress.Parse("185.51.200.2"), 53),
            new IPEndPoint(IPAddress.Parse("185.55.226.26"), 53),
            new IPEndPoint(IPAddress.Parse("185.55.225.25"), 53),
            new IPEndPoint(IPAddress.Parse("91.92.255.160"), 53),
            new IPEndPoint(IPAddress.Parse("78.157.42.100"), 53),
            new IPEndPoint(IPAddress.Parse("78.157.42.101"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.10"), 53),
            new IPEndPoint(IPAddress.Parse("10.202.10.11"), 53),
            new IPEndPoint(IPAddress.Parse("94.103.125.157"), 53),
            new IPEndPoint(IPAddress.Parse("94.103.125.158"), 53)
        };

        private static readonly string[] SplitHelloDohEndpoints = new[]
        {
            "https://1.1.1.1/dns-query",
            "https://8.8.8.8/dns-query",
            "https://94.140.14.14/dns-query",
            "https://dns.google/dns-query"
        };

        private static readonly string[] AntiSanctionDohEndpoints = new[]
        {
            "https://dns.403.online/dns-query"
        };

        private static readonly string[] IranCensoredExclusionDomains = new[]
        {
            "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media", "discordcdn.com",
            "discord.co", "discord.gift", "discord.new", "discord.design", "discord.dev", "discordstatus.com",
            "dis.gd", "inv.wtf", "discordsays.com", "cloudflare-ech.com",
            "youtube.com", "youtu.be", "googlevideo.com", "ytimg.com", "ggpht.com", "googleusercontent.com",
            "youtubei.googleapis.com", "youtube-nocookie.com", "youtube.googleapis.com", "gvt1.com",
            "instagram.com", "cdninstagram.com", "threads.net", "threads.com",
            "whatsapp.com", "whatsapp.net", "wa.me",
            "telegram.org", "t.me", "telegram.me", "telesco.pe", "cdn-telegram.org", "telegram-cdn.org",
            "telegra.ph", "tx.me", "tg.dev", "tdesktop.com",
            "x.com", "twitter.com", "twimg.com", "t.co",
            "twitch.tv", "jtvnw.net", "ttvnw.net", "twitchcdn.net",
            "reddit.com", "redd.it", "redditstatic.com", "redditmedia.com",
            "facebook.com", "messenger.com", "fbcdn.net", "fbsbx.com", "facebook.net",
            "soundcloud.com", "sndcdn.com",
            "pinterest.com", "pinimg.com", "pin.it",
            "tiktok.com", "tiktokcdn.com", "tiktokv.com", "ttwstatic.com", "musical.ly",
            "kick.com", "ivschannels.net", "pusher.com",
            "roblox.com", "rbxcdn.com",
            "steamcommunity.com", "steampowered.com", "steamstatic.com", "steamcontent.com", "steamgames.com",
            "steam-chat.com", "steamusercontent.com", "valvesoftware.com",
            "i.scdn.co", "mosaic.scdn.co", "daily-mix.scdn.co", "newjams-images.scdn.co",
            "audio-fa.scdn.co", "audio4-fa.scdn.co", "heads-fa.scdn.co",
            "seeded-session-images.scdn.co", "thisis-images.scdn.co", "lineup-images.scdn.co",
            "charts-images.scdn.co", "canvaz.scdn.co", "encore.scdn.co", "misc.scdn.co",
            "profile-images.scdn.co", "t.scdn.co", "p.scdn.co", "pl.scdn.co", "heads-ak.scdn.co",
            "audio-ak.scdn.co", "scdn.co", "spotifycdn.com",
            "audio-ak-spotify-com.akamaized.net", "audio4-ak-spotify-com.akamaized.net",
            "audio-akp-bbr-spotify-com.akamaized.net", "heads-ak-spotify-com.akamaized.net"
        };

        private static readonly string[] GamingSanctionDomains = new[]
        {
            "riotgames.com", "riotcdn.net", "pvp.net", "playvalorant.com", "valorant.com",
            "leagueoflegends.com", "lolesports.com", "rgpub.io",
            "epicgames.com", "epicgames.dev", "epicgamescdn.com", "unrealengine.com",
            "epicgames-download1.akamaized.net", "egdownload.fastly-edge.com",
            "fortnite.com", "rocketleague.com", "psyonix.com", "easy.ac", "eac-cdn.com",
            "rockstargames.com", "rsg.sc", "take2games.com",
            "gamedownloads-rockstargames-com.akamaized.net",
            "media-rockstargames-com.akamaized.net",
            "videos-rockstargames-com.akamaized.net",
            "ea.com", "origin.com", "respawn.com", "electronicarts.com", "tnt-ea.com",
            "battlefield.com", "origin-a.akamaihd.net", "eaassets-a.akamaihd.net",
            "battle.net", "blizzard.com", "activision.com", "callofduty.com", "overwatch.com",
            "demonware.net", "blzddist1-a.akamaihd.net",
            "ubisoft.com", "ubi.com", "uplay.com", "rainbow6.com", "battleye.com",
            "xboxlive.com", "xbox.com", "playfabapi.com",
            "minecraft.net", "mojang.com", "minecraftservices.com",
            "pubg.com", "krafton.com", "battlegrounds.com",
            "warframe.com", "digitalextremes.com",
            "deadbydaylight.com", "bhvr.com",
            "pathofexile.com", "pathofexile2.com",
            "faceit.com", "faceit-cdn.net",
            "gog.com", "gogalaxy.com",
            "hoyoverse.com", "mihoyo.com", "hoyolab.com", "starrail.com",
            "kurogames.com",
            "curseforge.com", "modrinth.com",
            "fivem.net", "cfx.re"
        };

        private static readonly string[] GeneralSanctionDomains = new[]
        {
            "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com", "sora.com",
            "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com",
            "makersuite.google.com", "notebooklm.google.com", "ai.google.dev",
            "alkalimakersuite-pa.clients6.google.com", "proactivebackend-pa.googleapis.com",
            "signaler-pa.clients6.google.com", "bard.google.com",
            "claude.ai", "anthropic.com", "claudeusercontent.com",
            "docker.io", "docker.com", "ghcr.io",
            "api.githubcopilot.com", "copilot-proxy.githubusercontent.com",
            "cursor.sh", "cursor.com",
            "huggingface.co", "cdn-lfs.huggingface.co",
            "npmjs.org", "pypi.org", "files.pythonhosted.org",
            "gitlab.com", "developers.google.com", "marketplace.visualstudio.com",
            "open.spotify.com", "spotify.com", "accounts.spotify.com",
            "api.spotify.com", "api-partner.spotify.com", "spclient.wg.spotify.com",
            "gew1-spclient.spotify.com", "gae2-spclient.spotify.com", "guc3-spclient.spotify.com",
            "gew4-spclient.spotify.com", "apresolve.spotify.com", "ap.spotify.com",
            "resolve.spotify.com", "login5.spotify.com", "clienttoken.spotify.com",
            "dealer.spotify.com", "gew1-dealer.spotify.com", "guc3-dealer.spotify.com",
            "gae2-dealer.spotify.com", "gew4-dealer.spotify.com",
            "xpui.app.spotify.com", "spoti.fi"
        };

        private static readonly IPAddress TurkTelekomBlockIPv6 = IPAddress.Parse("2a01:358:4014:a00::3");

        private readonly ConcurrentDictionary<string, (IPAddress[] Ips, DateTimeOffset ExpiresAt, bool IsAntiSanction)> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Lazy<Task<IPAddress[]>>> _inflight = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, HttpClient> _httpClients = new();
        private HttpClient? _splitDohClient;
        private readonly object _splitDohLock = new();
        private readonly ConcurrentDictionary<uint, byte> _antiSanctionProxyIps = new();
        private readonly CancellationTokenSource _disposeCts = new();
        private volatile IPEndPoint[] _workingGamingAntiSanction = Array.Empty<IPEndPoint>();
        private volatile IPEndPoint[] _workingGeneralAntiSanction = Array.Empty<IPEndPoint>();
        private volatile bool _antiSanctionDohAvailable;
        private long _dohResolutionCount;
        private long _edgeFallbackCount;
        private int _edgeRoundRobinIndex;
        private int _dnsQueryId;
        private volatile string _lastDohSummary = "pending";
        private bool _disposed;

        public string LastDohSummary => _lastDohSummary;
        public long DohResolutionCount => Interlocked.Read(ref _dohResolutionCount);
        public long EdgeFallbackCount => Interlocked.Read(ref _edgeFallbackCount);
        public bool HasWorkingAntiSanctionDns =>
            _workingGamingAntiSanction.Length > 0 || _workingGeneralAntiSanction.Length > 0 || _antiSanctionDohAvailable;

        public static bool IsGamingSanctionDomain(string? host)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }

            string normalized = host.Trim().TrimEnd('.');
            if (MatchesAnyDomain(normalized, IranCensoredExclusionDomains))
            {
                return false;
            }

            return MatchesAnyDomain(normalized, GamingSanctionDomains);
        }

        public static bool IsSanctionBypassDomain(string? host)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }

            string normalized = host.Trim().TrimEnd('.');
            if (MatchesAnyDomain(normalized, IranCensoredExclusionDomains))
            {
                return false;
            }

            return MatchesAnyDomain(normalized, GamingSanctionDomains)
                || MatchesAnyDomain(normalized, GeneralSanctionDomains);
        }

        public static bool IsAntiSanctionRangeIPv4(IPAddress? address)
        {
            if (address is null || address.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            Span<byte> bytes = stackalloc byte[4];
            if (!address.TryWriteBytes(bytes, out _))
            {
                return false;
            }

            return bytes[0] == 10 && bytes[1] == 202;
        }

        public static bool IsValidAntiSanctionIPv4(IPAddress? address)
        {
            if (address is null || address.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            if (IsAntiSanctionRangeIPv4(address))
            {
                return true;
            }

            return !IsPoisonedOrInvalidIPv4(address);
        }

        public static uint IPv4ToBigEndianUInt32(IPAddress address)
        {
            Span<byte> b = stackalloc byte[4];
            address.TryWriteBytes(b, out _);
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }

        public bool IsKnownAntiSanctionProxyIp(uint ipv4Be)
        {
            byte b0 = (byte)(ipv4Be >> 24);
            byte b1 = (byte)((ipv4Be >> 16) & 0xFF);
            if (b0 == 10 && b1 == 202)
            {
                return true;
            }

            return _antiSanctionProxyIps.ContainsKey(ipv4Be);
        }

        public bool IsKnownAntiSanctionProxyIp(IPAddress address)
        {
            if (address is null || address.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            return IsKnownAntiSanctionProxyIp(IPv4ToBigEndianUInt32(address));
        }

        public bool TryGetCachedIPv4(string host, out IPAddress[] ips, out bool isAntiSanction)
        {
            ips = Array.Empty<IPAddress>();
            isAntiSanction = false;
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }

            string normalized = host.Trim().TrimEnd('.');
            if (_cache.TryGetValue(normalized, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow && cached.Ips.Length > 0)
            {
                ips = cached.Ips;
                isAntiSanction = cached.IsAntiSanction;
                return true;
            }

            return false;
        }

        public static bool IsPoisonedOrInvalidIPv4(IPAddress address)
        {
            if (address is null || address.AddressFamily != AddressFamily.InterNetwork)
            {
                return true;
            }

            Span<byte> bytes = stackalloc byte[4];
            if (!address.TryWriteBytes(bytes, out _))
            {
                return true;
            }

            byte b0 = bytes[0];
            byte b1 = bytes[1];
            byte b2 = bytes[2];
            byte b3 = bytes[3];

            if (b0 == 0) return true;
            if (b0 == 10) return true;
            if (b0 == 100 && b1 >= 64 && b1 <= 127) return true;
            if (b0 == 127) return true;
            if (b0 == 169 && b1 == 254) return true;
            if (b0 == 172 && b1 >= 16 && b1 <= 31) return true;
            if (b0 == 192 && b1 == 0 && b2 == 0) return true;
            if (b0 == 192 && b1 == 0 && b2 == 2) return true;
            if (b0 == 192 && b1 == 168) return true;
            if (b0 == 195 && b1 == 175 && b2 == 254 && (b3 == 2 || b3 == 3)) return true;
            if (b0 == 198 && (b1 == 18 || b1 == 19)) return true;
            if (b0 == 198 && b1 == 51 && b2 == 100) return true;
            if (b0 == 203 && b1 == 0 && b2 == 113) return true;
            if (b0 >= 224) return true;

            return false;
        }

        public static byte[] BuildDnsQuery(string host, ushort id = 0x1A2B)
        {
            if (host is null)
            {
                throw new ArgumentException("Host cannot be null.", nameof(host));
            }

            var normalized = host.Trim().TrimEnd('.');
            if (string.IsNullOrEmpty(normalized))
            {
                throw new ArgumentException("Host cannot be empty.", nameof(host));
            }

            if (Encoding.ASCII.GetByteCount(normalized) > 253)
            {
                throw new ArgumentException("Host name exceeds 253 bytes.", nameof(host));
            }

            var labels = normalized.Split('.');
            foreach (var label in labels)
            {
                if (label.Length == 0)
                {
                    throw new ArgumentException("Host contains an empty label.", nameof(host));
                }

                if (Encoding.ASCII.GetByteCount(label) > 63)
                {
                    throw new ArgumentException("Host label exceeds 63 bytes.", nameof(host));
                }
            }

            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            writer.Write((byte)(id >> 8));
            writer.Write((byte)(id & 0xFF));
            writer.Write((byte)0x01);
            writer.Write((byte)0x00);
            writer.Write((byte)0x00);
            writer.Write((byte)0x01);
            writer.Write((byte)0x00);
            writer.Write((byte)0x00);
            writer.Write((byte)0x00);
            writer.Write((byte)0x00);
            writer.Write((byte)0x00);
            writer.Write((byte)0x00);

            foreach (var label in labels)
            {
                var labelBytes = Encoding.ASCII.GetBytes(label);
                writer.Write((byte)labelBytes.Length);
                writer.Write(labelBytes);
            }

            writer.Write((byte)0x00);
            writer.Write((byte)0x00);
            writer.Write((byte)0x01);
            writer.Write((byte)0x00);
            writer.Write((byte)0x01);

            return stream.ToArray();
        }

        public static IPAddress? ParseFirstCleanIPv4(byte[] packet)
        {
            var list = ParseCleanIPv4List(packet, expectedTransactionId: null);
            return list.Length > 0 ? list[0] : null;
        }

        public static IPAddress? ParseFirstCleanIPv4(byte[] packet, ushort expectedTransactionId)
        {
            var list = ParseCleanIPv4List(packet, (ushort?)expectedTransactionId);
            return list.Length > 0 ? list[0] : null;
        }

        public static IPAddress[] ParseCleanIPv4List(byte[] packet, ushort? expectedTransactionId = null) =>
            ParseIPv4ListInternal(packet, expectedTransactionId, allowAntiSanctionRange: false);

        public static IPAddress[] ParseAntiSanctionIPv4List(byte[] packet, ushort? expectedTransactionId = null) =>
            ParseIPv4ListInternal(packet, expectedTransactionId, allowAntiSanctionRange: true);

        private static IPAddress[] ParseIPv4ListInternal(byte[] packet, ushort? expectedTransactionId, bool allowAntiSanctionRange)
        {
            if (packet is null || packet.Length < 12)
            {
                return Array.Empty<IPAddress>();
            }

            if (expectedTransactionId.HasValue)
            {
                ushort id = (ushort)((packet[0] << 8) | packet[1]);
                if (id != expectedTransactionId.Value)
                {
                    return Array.Empty<IPAddress>();
                }
            }

            ushort flags = (ushort)((packet[2] << 8) | packet[3]);
            bool qr = (flags & 0x8000) != 0;
            int rcode = flags & 0x000F;
            if (!qr || rcode != 0)
            {
                return Array.Empty<IPAddress>();
            }

            int qdCount = (packet[4] << 8) | packet[5];
            int anCount = (packet[6] << 8) | packet[7];
            if (anCount == 0)
            {
                return Array.Empty<IPAddress>();
            }

            int offset = 12;
            for (int i = 0; i < qdCount; i++)
            {
                if (!TrySkipName(packet, ref offset))
                {
                    return Array.Empty<IPAddress>();
                }

                if (offset + 4 > packet.Length)
                {
                    return Array.Empty<IPAddress>();
                }

                offset += 4;
            }

            var results = new List<IPAddress>(Math.Min(anCount, 8));
            for (int i = 0; i < anCount; i++)
            {
                if (!TrySkipName(packet, ref offset))
                {
                    break;
                }

                if (offset + 10 > packet.Length)
                {
                    break;
                }

                ushort type = (ushort)((packet[offset] << 8) | packet[offset + 1]);
                ushort cls = (ushort)((packet[offset + 2] << 8) | packet[offset + 3]);
                ushort rdlength = (ushort)((packet[offset + 8] << 8) | packet[offset + 9]);
                offset += 10;

                if (offset + rdlength > packet.Length)
                {
                    break;
                }

                if (type == 1 && cls == 1 && rdlength == 4)
                {
                    var ip = new IPAddress(packet.AsSpan(offset, 4));
                    bool valid = allowAntiSanctionRange ? IsValidAntiSanctionIPv4(ip) : !IsPoisonedOrInvalidIPv4(ip);
                    if (valid && !results.Contains(ip))
                    {
                        results.Add(ip);
                        if (results.Count >= 8)
                        {
                            break;
                        }
                    }
                }

                offset += rdlength;
            }

            return results.Count > 0 ? results.ToArray() : Array.Empty<IPAddress>();
        }

        private static bool IsAuthoritativeNoDataResponse(byte[] packet)
        {
            if (packet is null || packet.Length < 12)
            {
                return false;
            }

            ushort flags = (ushort)((packet[2] << 8) | packet[3]);
            bool qr = (flags & 0x8000) != 0;
            int rcode = flags & 0x000F;
            int qdCount = (packet[4] << 8) | packet[5];
            int anCount = (packet[6] << 8) | packet[7];
            return qr && qdCount >= 1 && anCount == 0 && (rcode == 0 || rcode == 3);
        }

        private static bool TrySkipName(byte[] packet, ref int offset)
        {
            while (true)
            {
                if (offset >= packet.Length)
                {
                    return false;
                }

                byte b = packet[offset];
                if (b == 0)
                {
                    offset++;
                    return true;
                }

                int marker = b & 0xC0;
                if (marker == 0xC0)
                {
                    if (offset + 2 > packet.Length)
                    {
                        return false;
                    }

                    int pointerTarget = ((b & 0x3F) << 8) | packet[offset + 1];
                    if (pointerTarget >= packet.Length)
                    {
                        return false;
                    }

                    offset += 2;
                    return true;
                }

                if (marker != 0)
                {
                    return false;
                }

                int labelLen = b;
                offset++;
                if (offset + labelLen > packet.Length)
                {
                    return false;
                }

                offset += labelLen;
            }
        }

        public static bool IsDiscordEdgeHost(string host) => GetFallbackPool(host) is not null;

        public bool TryGetFallbackIp(string host, out IPAddress? fallbackIp)
        {
            if (TryGetFallbackPool(host, out var ips) && ips.Length > 0)
            {
                fallbackIp = ips[0];
                return true;
            }

            fallbackIp = null;
            return false;
        }

        public bool TryGetFallbackPool(string host, out IPAddress[] fallbackIps)
        {
            var pool = GetFallbackPool(host);
            if (pool is null || pool.Length == 0)
            {
                fallbackIps = Array.Empty<IPAddress>();
                return false;
            }

            int start = (int)((uint)Interlocked.Increment(ref _edgeRoundRobinIndex) % (uint)pool.Length);
            var ordered = new IPAddress[pool.Length];
            for (int i = 0; i < pool.Length; i++)
            {
                ordered[i] = IPAddress.Parse(pool[(start + i) % pool.Length]);
            }

            fallbackIps = ordered;
            return true;
        }

        private static string[]? GetFallbackPool(string host)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return null;
            }

            var normalized = host.Trim().TrimEnd('.');
            if (MatchesAnyDomain(normalized, DiscordStaticDomains))
            {
                return DiscordStaticIps;
            }

            if (MatchesAnyDomain(normalized, DiscordStaticEdgeDomains))
            {
                return DiscordStaticEdgeIps;
            }

            if (MatchesAnyDomain(normalized, DiscordUpdaterGcpDomains))
            {
                return DiscordUpdaterGcpIps;
            }

            if (MatchesAnyDomain(normalized, DiscordLegacyDlDomains))
            {
                return DiscordLegacyDlIps;
            }

            if (MatchesAnyDomain(normalized, DiscordEdgeDomains))
            {
                return DiscordCloudflareEdgeIps;
            }

            if (MatchesAnyDomain(normalized, EpicWebDomains))
            {
                return EpicWebIps;
            }

            if (MatchesAnyDomain(normalized, RockstarSocialDomains))
            {
                return RockstarSocialIps;
            }

            if (MatchesAnyDomain(normalized, RockstarRosDomains))
            {
                return RockstarRosIps;
            }

            if (MatchesAnyDomain(normalized, RockstarDownloadDomains))
            {
                return RockstarDownloadIps;
            }

            if (MatchesAnyDomain(normalized, WhatsAppDomains))
            {
                return WhatsAppIps;
            }

            if (MatchesAnyDomain(normalized, InstagramDomains) || MatchesAnyDomain(normalized, FacebookDomains))
            {
                return InstagramIps;
            }

            if (MatchesAnyDomain(normalized, TelegramDc13Domains))
            {
                return TelegramDc13Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramKws13Domains))
            {
                return TelegramKws13Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramDc5Domains))
            {
                return TelegramDc5Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramKws5Domains))
            {
                return TelegramKws5Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramCdn1Domains))
            {
                return TelegramCdn1Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramCdn4Domains))
            {
                return TelegramCdn4Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramCdn5Domains))
            {
                return TelegramCdn5Ips;
            }

            if (MatchesAnyDomain(normalized, TelegramApiDomains))
            {
                return TelegramApiIps;
            }

            if (MatchesAnyDomain(normalized, TelegramTelegraphDomains))
            {
                return TelegramTelegraphIps;
            }

            if (MatchesAnyDomain(normalized, TelegramDomains))
            {
                return TelegramIps;
            }

            if (MatchesAnyDomain(normalized, YouTubeDomains))
            {
                return YouTubeIps;
            }

            if (MatchesAnyDomain(normalized, SteamDomains))
            {
                return SteamIps;
            }

            if (MatchesAnyDomain(normalized, RobloxDomains))
            {
                return RobloxIps;
            }

            if (MatchesAnyDomain(normalized, TwitterCdnDomains))
            {
                return TwitterCdnIps;
            }

            if (MatchesAnyDomain(normalized, TwitterDomains))
            {
                return TwitterIps;
            }

            if (MatchesAnyDomain(normalized, TwitchUsherDomains))
            {
                return TwitchUsherIps;
            }

            if (MatchesAnyDomain(normalized, TwitchDomains))
            {
                return TwitchIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyApiDomains))
            {
                return SpotifyApiIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyImageFastlyDomains))
            {
                return SpotifyImageFastlyIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyImageFastlyCdnDomains))
            {
                return SpotifyImageFastlyCdnIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyOpenCdnDomains))
            {
                return SpotifyOpenCdnIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyHeadsFastlyDomains))
            {
                return SpotifyHeadsFastlyIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyWebDomains))
            {
                return SpotifyWebIps;
            }

            if (MatchesAnyDomain(normalized, SpotifyImageAkamaiDomains))
            {
                return SpotifyImageAkamaiIps;
            }

            if (MatchesAnyDomain(normalized, SoundCloudDomains))
            {
                return SoundCloudIps;
            }

            if (MatchesAnyDomain(normalized, PinterestCdnDomains))
            {
                return PinterestCdnIps;
            }

            if (MatchesAnyDomain(normalized, PinterestWebDomains))
            {
                return PinterestWebIps;
            }

            if (MatchesAnyDomain(normalized, RedditDomains))
            {
                return RedditIps;
            }

            return null;
        }

        private static bool MatchesAnyDomain(string normalizedHost, string[] domains)
        {
            for (int i = 0; i < domains.Length; i++)
            {
                var domain = domains[i];
                if (normalizedHost.Equals(domain, StringComparison.OrdinalIgnoreCase)
                    || normalizedHost.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public void ReportIpFailure(string host, IPAddress failedIp)
        {
            if (_disposed || string.IsNullOrWhiteSpace(host) || failedIp is null)
            {
                return;
            }

            var normalized = host.Trim().TrimEnd('.');
            if (!_cache.TryGetValue(normalized, out var entry) || entry.Ips.Length == 0)
            {
                return;
            }

            if (entry.Ips.Length == 1)
            {
                if (entry.Ips[0].Equals(failedIp))
                {
                    _cache.TryRemove(normalized, out _);
                }
                return;
            }

            var rotated = new List<IPAddress>(entry.Ips.Length);
            bool found = false;
            for (int i = 0; i < entry.Ips.Length; i++)
            {
                if (entry.Ips[i].Equals(failedIp))
                {
                    found = true;
                    continue;
                }
                rotated.Add(entry.Ips[i]);
            }

            if (!found)
            {
                return;
            }

            rotated.Add(failedIp);
            _cache[normalized] = (rotated.ToArray(), entry.ExpiresAt, entry.IsAntiSanction);
        }

        public async Task<IPAddress?> ResolveIPv4Async(string host, int backendSocksPort, CancellationToken token)
        {
            var candidates = await ResolveIPv4CandidatesAsync(host, backendSocksPort, token).ConfigureAwait(false);
            return candidates.Length > 0 ? candidates[0] : null;
        }

        public async Task<IPAddress[]> ResolveIPv4CandidatesAsync(string host, int backendSocksPort, CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (string.IsNullOrWhiteSpace(host))
            {
                _lastDohSummary = "failed";
                return Array.Empty<IPAddress>();
            }

            var normalized = host.Trim().TrimEnd('.');

            if (IPAddress.TryParse(normalized, out var directIp))
            {
                return IsValidAntiSanctionIPv4(directIp) ? new[] { directIp } : Array.Empty<IPAddress>();
            }

            if (_cache.TryGetValue(normalized, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow)
            {
                return cached.Ips;
            }

            string inflightKey = $"{normalized}|{backendSocksPort}";
            var entry = _inflight.GetOrAdd(
                inflightKey,
                _ => new Lazy<Task<IPAddress[]>>(() => ResolveAndRemoveAsync(normalized, backendSocksPort, inflightKey)));

            try
            {
                return await entry.Value.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
        }

        private async Task<IPAddress[]> ResolveAndRemoveAsync(string normalized, int backendSocksPort, string inflightKey)
        {
            try
            {
                return await ResolveCoreAsync(normalized, backendSocksPort, _disposeCts.Token).ConfigureAwait(false);
            }
            finally
            {
                _inflight.TryRemove(inflightKey, out _);
            }
        }

        public static async Task<bool> ProbeUdpDnsServerAsync(string ipAddress, int port, CancellationToken token)
        {
            try
            {
                if (!IPAddress.TryParse(ipAddress, out var ip))
                {
                    return false;
                }

                ushort id = 0x4B21;
                byte[] query = BuildDnsQuery("discord.com", id);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(750);

                using var udp = new UdpClient(AddressFamily.InterNetwork);
                var endpoint = new IPEndPoint(ip, port);
                await udp.SendAsync(query, endpoint, cts.Token).ConfigureAwait(false);
                var response = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);
                if (!response.RemoteEndPoint.Address.Equals(ip))
                {
                    return false;
                }

                return ParseFirstCleanIPv4(response.Buffer, id) is not null;
            }
            catch
            {
                return false;
            }
        }

        private IPEndPoint[]? _preferredAntiSanction;

        public void SetPreferredAntiSanctionDns(IEnumerable<string>? preferredIps)
        {
            if (preferredIps == null)
            {
                Volatile.Write(ref _preferredAntiSanction, null);
                return;
            }
            var list = new List<IPEndPoint>();
            foreach (string raw in preferredIps)
            {
                if (IPAddress.TryParse(raw?.Trim(), out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    list.Add(new IPEndPoint(ip, 53));
                }
            }
            Volatile.Write(ref _preferredAntiSanction, list.Count > 0 ? list.ToArray() : null);
        }

        private static IPEndPoint[] OrderAntiSanctionEndpoints(IPEndPoint[] defaults, IPEndPoint[]? preferred)
        {
            if (preferred == null || preferred.Length == 0)
            {
                return defaults;
            }
            var ordered = new List<IPEndPoint>(defaults.Length + preferred.Length);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ep in preferred)
            {
                if (seen.Add(ep.Address.ToString())) ordered.Add(ep);
            }
            foreach (var ep in defaults)
            {
                if (seen.Add(ep.Address.ToString())) ordered.Add(ep);
            }
            return ordered.ToArray();
        }

        public async Task<bool> ProbeAntiSanctionDnsAsync(CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            probeCts.CancelAfter(TimeSpan.FromMilliseconds(1100));

            var preferred = Volatile.Read(ref _preferredAntiSanction);
            var gamingList = OrderAntiSanctionEndpoints(GamingAntiSanctionEndpoints, preferred);
            var generalList = OrderAntiSanctionEndpoints(GeneralAntiSanctionEndpoints, preferred);

            var gamingTasks = new List<Task<(IPEndPoint Endpoint, long RttMs)?>>(gamingList.Length);
            ushort gamingId = (ushort)(((uint)Interlocked.Increment(ref _dnsQueryId) & 0xFFFFu) | 1u);
            byte[] gamingQuery = BuildDnsQuery("store.epicgames.com", gamingId);
            foreach (var ep in gamingList)
            {
                gamingTasks.Add(ProbeSingleAntiSanctionUdpAsync(ep, gamingQuery, gamingId, probeCts.Token));
            }

            var generalTasks = new List<Task<(IPEndPoint Endpoint, long RttMs)?>>(generalList.Length);
            ushort generalId = (ushort)(((uint)Interlocked.Increment(ref _dnsQueryId) & 0xFFFFu) | 1u);
            byte[] generalQuery = BuildDnsQuery("api.openai.com", generalId);
            foreach (var ep in generalList)
            {
                generalTasks.Add(ProbeSingleAntiSanctionUdpAsync(ep, generalQuery, generalId, probeCts.Token));
            }

            var dohTask = ProbeAntiSanctionDohAsync(BuildDnsQuery("api.openai.com"), probeCts.Token);
            await Task.WhenAll(Task.WhenAll(gamingTasks), Task.WhenAll(generalTasks), dohTask).ConfigureAwait(false);

            var gamingWinners = gamingTasks
                .Where(t => t.IsCompletedSuccessfully && t.Result.HasValue)
                .Select(t => t.Result!.Value)
                .OrderBy(x => x.RttMs)
                .Select(x => x.Endpoint)
                .ToArray();

            var generalWinners = generalTasks
                .Where(t => t.IsCompletedSuccessfully && t.Result.HasValue)
                .Select(t => t.Result!.Value)
                .OrderBy(x => x.RttMs)
                .Select(x => x.Endpoint)
                .ToArray();

            _workingGamingAntiSanction = gamingWinners;
            _workingGeneralAntiSanction = generalWinners;
            _antiSanctionDohAvailable = dohTask.IsCompletedSuccessfully && dohTask.Result;
            return HasWorkingAntiSanctionDns;
        }

        private static async Task<(IPEndPoint Endpoint, long RttMs)?> ProbeSingleAntiSanctionUdpAsync(
            IPEndPoint endpoint,
            byte[] query,
            ushort expectedId,
            CancellationToken token)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var udp = new UdpClient(AddressFamily.InterNetwork);
                await udp.SendAsync(query, endpoint, token).ConfigureAwait(false);
                var response = await udp.ReceiveAsync(token).ConfigureAwait(false);
                sw.Stop();
                if (!response.RemoteEndPoint.Address.Equals(endpoint.Address))
                {
                    return null;
                }

                var parsed = ParseAntiSanctionIPv4List(response.Buffer, expectedId);
                return parsed.Length > 0 ? (endpoint, Math.Max(1, sw.ElapsedMilliseconds)) : null;
            }
            catch
            {
                return null;
            }
        }

        private async Task<bool> ProbeAntiSanctionDohAsync(byte[] query, CancellationToken token)
        {
            try
            {
                var client = GetOrCreateHttpClient(0);
                foreach (string endpoint in AntiSanctionDohEndpoints)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-message"));
                    var content = new ByteArrayContent(query);
                    content.Headers.ContentType = new MediaTypeHeaderValue("application/dns-message");
                    request.Content = content;

                    using var response = await client.SendAsync(request, token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        continue;
                    }

                    byte[] body = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
                    if (ParseAntiSanctionIPv4List(body).Length > 0)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        private async Task<IPAddress[]> QueryAntiSanctionPoolAsync(string normalized, byte[] query, ushort queryId, bool gamingPriority, CancellationToken token)
        {
            var pool = gamingPriority ? _workingGamingAntiSanction : _workingGeneralAntiSanction;
            if (pool.Length == 0)
            {
                pool = gamingPriority ? _workingGeneralAntiSanction : _workingGamingAntiSanction;
            }

            int take = Math.Min(pool.Length, 4);
            if (take > 0)
            {
                using var raceCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                raceCts.CancelAfter(TimeSpan.FromMilliseconds(950));
                var winnerTcs = new TaskCompletionSource<IPAddress[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
                var tasks = new List<Task>(take);

                for (int i = 0; i < take; i++)
                {
                    var ep = pool[i];
                    tasks.Add(QuerySingleAntiSanctionUdpAsync(ep, query, queryId, winnerTcs, raceCts));
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
                if (winnerTcs.Task.IsCompletedSuccessfully && winnerTcs.Task.Result is { Length: > 0 } winner)
                {
                    return winner;
                }
            }

            if (_antiSanctionDohAvailable)
            {
                try
                {
                    using var dohCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    dohCts.CancelAfter(TimeSpan.FromMilliseconds(1300));
                    var client = GetOrCreateHttpClient(0);
                    foreach (string endpoint in AntiSanctionDohEndpoints)
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-message"));
                        var content = new ByteArrayContent(BuildDnsQuery(normalized));
                        content.Headers.ContentType = new MediaTypeHeaderValue("application/dns-message");
                        request.Content = content;

                        using var response = await client.SendAsync(request, dohCts.Token).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                        {
                            continue;
                        }

                        byte[] body = await response.Content.ReadAsByteArrayAsync(dohCts.Token).ConfigureAwait(false);
                        var parsed = ParseAntiSanctionIPv4List(body);
                        if (parsed.Length > 0)
                        {
                            return parsed;
                        }
                    }
                }
                catch
                {
                }
            }

            return Array.Empty<IPAddress>();
        }

        private static async Task QuerySingleAntiSanctionUdpAsync(
            IPEndPoint endpoint,
            byte[] query,
            ushort expectedId,
            TaskCompletionSource<IPAddress[]?> winnerTcs,
            CancellationTokenSource raceCts)
        {
            try
            {
                using var udp = new UdpClient(AddressFamily.InterNetwork);
                await udp.SendAsync(query, endpoint, raceCts.Token).ConfigureAwait(false);
                var response = await udp.ReceiveAsync(raceCts.Token).ConfigureAwait(false);
                if (!response.RemoteEndPoint.Address.Equals(endpoint.Address))
                {
                    return;
                }

                var parsed = ParseAntiSanctionIPv4List(response.Buffer, expectedId);
                if (parsed.Length > 0 && winnerTcs.TrySetResult(parsed))
                {
                    try { raceCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
            }
            catch
            {
            }
        }

        private sealed record DnsResolutionResult(IPAddress[] Ips, bool AuthoritativeEmpty, string Summary);

        private async Task<IPAddress[]> ResolveCoreAsync(string normalized, int backendSocksPort, CancellationToken token)
        {
            if (_cache.TryGetValue(normalized, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow)
            {
                return cached.Ips;
            }

            byte[] query;
            ushort queryId = (ushort)(((uint)Interlocked.Increment(ref _dnsQueryId) & 0xFFFFu) | 1u);
            try
            {
                query = BuildDnsQuery(normalized, queryId);
            }
            catch (ArgumentException)
            {
                _lastDohSummary = "failed";
                return Array.Empty<IPAddress>();
            }

            if (IsSanctionBypassDomain(normalized) && HasWorkingAntiSanctionDns)
            {
                bool gamingPriority = IsGamingSanctionDomain(normalized);
                var antiSanctionIps = await QueryAntiSanctionPoolAsync(normalized, query, queryId, gamingPriority, token).ConfigureAwait(false);
                if (antiSanctionIps.Length > 0)
                {
                    for (int i = 0; i < antiSanctionIps.Length; i++)
                    {
                        if (antiSanctionIps[i].AddressFamily == AddressFamily.InterNetwork)
                        {
                            _antiSanctionProxyIps[IPv4ToBigEndianUInt32(antiSanctionIps[i])] = 1;
                        }
                    }

                    Interlocked.Increment(ref _dohResolutionCount);
                    _lastDohSummary = gamingPriority ? "smart-dns (gaming)" : "smart-dns (anti-sanction)";
                    _cache[normalized] = (antiSanctionIps, DateTimeOffset.UtcNow.AddMinutes(5), true);
                    return antiSanctionIps;
                }
            }

            bool dohAuthoritativeEmpty;
            using (var raceCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                byte[] dohQuery = BuildDnsQuery(normalized);
                var winnerTcs = new TaskCompletionSource<DnsResolutionResult?>(TaskCreationOptions.RunContinuationsAsynchronously);

                var publicTask = RunDnsCandidateAsync(() => QueryPublicDnsAsync(query, queryId, raceCts.Token), winnerTcs, raceCts);
                var dohTask = QueryDohWithNegativeAsync(dohQuery, backendSocksPort, winnerTcs, raceCts);

                await Task.WhenAll(publicTask, dohTask).ConfigureAwait(false);
                if (winnerTcs.Task.IsCompletedSuccessfully && winnerTcs.Task.Result is { Ips.Length: > 0 } winner)
                {
                    Interlocked.Increment(ref _dohResolutionCount);
                    _lastDohSummary = winner.Summary;
                    _cache[normalized] = (winner.Ips, DateTimeOffset.UtcNow.AddMinutes(10), false);
                    return winner.Ips;
                }

                dohAuthoritativeEmpty = dohTask.IsCompletedSuccessfully && dohTask.Result;
            }

            if (dohAuthoritativeEmpty)
            {
                _lastDohSummary = "nxdomain";
                _cache[normalized] = (Array.Empty<IPAddress>(), DateTimeOffset.UtcNow.AddSeconds(30), false);
                return Array.Empty<IPAddress>();
            }

            if (TryGetFallbackPool(normalized, out var edgeIps) && edgeIps.Length > 0)
            {
                Interlocked.Increment(ref _edgeFallbackCount);
                _lastDohSummary = "edge-fallback";
                _cache[normalized] = (edgeIps, DateTimeOffset.UtcNow.AddSeconds(30), false);
                return edgeIps;
            }

            try
            {
                using var osCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                osCts.CancelAfter(TimeSpan.FromMilliseconds(900));
                var osAddresses = await Dns.GetHostAddressesAsync(normalized, osCts.Token).ConfigureAwait(false);
                var cleanOs = new List<IPAddress>(Math.Min(osAddresses.Length, 8));
                for (int i = 0; i < osAddresses.Length; i++)
                {
                    var osIp = osAddresses[i];
                    if (!IsPoisonedOrInvalidIPv4(osIp) && !cleanOs.Contains(osIp))
                    {
                        cleanOs.Add(osIp);
                        if (cleanOs.Count >= 8)
                        {
                            break;
                        }
                    }
                }

                if (cleanOs.Count > 0)
                {
                    var arr = cleanOs.ToArray();
                    _lastDohSummary = "system-dns";
                    _cache[normalized] = (arr, DateTimeOffset.UtcNow.AddMinutes(5), false);
                    return arr;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
            }

            _lastDohSummary = "failed";
            return Array.Empty<IPAddress>();
        }

        private static async Task RunDnsCandidateAsync(
            Func<Task<DnsResolutionResult?>> candidate,
            TaskCompletionSource<DnsResolutionResult?> winnerTcs,
            CancellationTokenSource raceCts)
        {
            try
            {
                var result = await candidate().ConfigureAwait(false);
                if (result is { Ips.Length: > 0 } && winnerTcs.TrySetResult(result))
                {
                    try { raceCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        private async Task<bool> QueryDohWithNegativeAsync(
            byte[] query,
            int backendSocksPort,
            TaskCompletionSource<DnsResolutionResult?> winnerTcs,
            CancellationTokenSource raceCts)
        {
            try
            {
                var result = await QueryDohParallelAsync(query, backendSocksPort, raceCts.Token).ConfigureAwait(false);
                if (result is { Ips.Length: > 0 })
                {
                    if (winnerTcs.TrySetResult(result))
                    {
                        try { raceCts.Cancel(); }
                        catch (ObjectDisposedException) { }
                    }
                    return false;
                }

                if (result is { AuthoritativeEmpty: true })
                {
                    try { raceCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                    return true;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }

            return false;
        }

        private static async Task<DnsResolutionResult?> QueryPublicDnsAsync(byte[] query, ushort expectedId, CancellationToken token)
        {
            using var raceCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            raceCts.CancelAfter(TimeSpan.FromMilliseconds(850));

            var winnerTcs = new TaskCompletionSource<DnsResolutionResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tasks = new List<Task>(NonStandardUdpDnsEndpoints.Length + StandardUdpDnsEndpoints.Length + PublicTcpDnsEndpoints.Length);

            foreach (var endpoint in NonStandardUdpDnsEndpoints)
            {
                tasks.Add(QueryUdpEndpointAsync(endpoint, query, expectedId, 0, winnerTcs, raceCts));
            }

            foreach (var endpoint in PublicTcpDnsEndpoints)
            {
                tasks.Add(QueryTcpEndpointAsync(endpoint, query, expectedId, winnerTcs, raceCts));
            }

            foreach (var endpoint in StandardUdpDnsEndpoints)
            {
                tasks.Add(QueryUdpEndpointAsync(endpoint, query, expectedId, 260, winnerTcs, raceCts));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
            return winnerTcs.Task.IsCompletedSuccessfully ? winnerTcs.Task.Result : null;
        }

        private static async Task QueryUdpEndpointAsync(
            IPEndPoint endpoint,
            byte[] query,
            ushort expectedId,
            int initialDelayMs,
            TaskCompletionSource<DnsResolutionResult?> winnerTcs,
            CancellationTokenSource raceCts)
        {
            var ct = raceCts.Token;
            try
            {
                if (initialDelayMs > 0)
                {
                    await Task.Delay(initialDelayMs, ct).ConfigureAwait(false);
                }

                using var udp = new UdpClient(AddressFamily.InterNetwork);
                await udp.SendAsync(query, endpoint, ct).ConfigureAwait(false);
                var response = await udp.ReceiveAsync(ct).ConfigureAwait(false);
                if (!response.RemoteEndPoint.Address.Equals(endpoint.Address))
                {
                    return;
                }

                var parsed = ParseCleanIPv4List(response.Buffer, expectedId);
                if (parsed.Length > 0 && winnerTcs.TrySetResult(new DnsResolutionResult(parsed, false, $"dns ({endpoint.Address}:{endpoint.Port})")))
                {
                    try { raceCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        private static async Task QueryTcpEndpointAsync(
            IPEndPoint endpoint,
            byte[] query,
            ushort expectedId,
            TaskCompletionSource<DnsResolutionResult?> winnerTcs,
            CancellationTokenSource raceCts)
        {
            var ct = raceCts.Token;
            try
            {
                await Task.Delay(80, ct).ConfigureAwait(false);
                using var tcp = new TcpClient(AddressFamily.InterNetwork);
                await tcp.ConnectAsync(endpoint.Address, endpoint.Port, ct).ConfigureAwait(false);
                var stream = tcp.GetStream();

                byte[] framed = new byte[2 + query.Length];
                framed[0] = (byte)(query.Length >> 8);
                framed[1] = (byte)(query.Length & 0xFF);
                Buffer.BlockCopy(query, 0, framed, 2, query.Length);
                await stream.WriteAsync(framed, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);

                byte[] lenBuf = new byte[2];
                await stream.ReadExactlyAsync(lenBuf, ct).ConfigureAwait(false);
                int msgLen = (lenBuf[0] << 8) | lenBuf[1];
                if (msgLen < 12 || msgLen > 4096)
                {
                    return;
                }

                byte[] body = new byte[msgLen];
                await stream.ReadExactlyAsync(body, ct).ConfigureAwait(false);
                var parsed = ParseCleanIPv4List(body, expectedId);
                if (parsed.Length > 0 && winnerTcs.TrySetResult(new DnsResolutionResult(parsed, false, $"dns-tcp ({endpoint.Address}:{endpoint.Port})")))
                {
                    try { raceCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        private async Task<DnsResolutionResult?> QueryDohParallelAsync(byte[] query, int backendSocksPort, CancellationToken token)
        {
            var client = GetOrCreateHttpClient(backendSocksPort > 0 ? backendSocksPort : 0);
            using var dohCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            dohCts.CancelAfter(TimeSpan.FromMilliseconds(2100));

            var winnerTcs = new TaskCompletionSource<DnsResolutionResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tasks = new List<Task<bool>>(DohEndpoints.Length);

            foreach (var endpoint in DohEndpoints)
            {
                tasks.Add(QuerySingleDohAsync(client, endpoint, query, winnerTcs, dohCts));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
            if (winnerTcs.Task.IsCompletedSuccessfully)
            {
                return winnerTcs.Task.Result;
            }

            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].IsCompletedSuccessfully && tasks[i].Result)
                {
                    return new DnsResolutionResult(Array.Empty<IPAddress>(), true, "nxdomain");
                }
            }

            if (backendSocksPort <= 0 && !token.IsCancellationRequested)
            {
                var splitClient = GetOrCreateSplitDohClient();
                using var splitCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                splitCts.CancelAfter(TimeSpan.FromMilliseconds(2200));
                var splitWinner = new TaskCompletionSource<DnsResolutionResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
                var splitTasks = new List<Task<bool>>(SplitHelloDohEndpoints.Length);
                foreach (var endpoint in SplitHelloDohEndpoints)
                {
                    splitTasks.Add(QuerySingleDohAsync(splitClient, endpoint, query, splitWinner, splitCts));
                }
                await Task.WhenAll(splitTasks).ConfigureAwait(false);
                if (splitWinner.Task.IsCompletedSuccessfully && splitWinner.Task.Result is { Ips.Length: > 0 } sr)
                {
                    return sr with { Summary = "split-" + sr.Summary };
                }
            }

            return null;
        }

        private HttpClient GetOrCreateSplitDohClient()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            lock (_splitDohLock)
            {
                _splitDohClient ??= SplitHelloHttp.CreateSplitHttpClient(TimeSpan.FromMilliseconds(1600), TimeSpan.FromMilliseconds(2200));
                return _splitDohClient;
            }
        }

        private static async Task<bool> QuerySingleDohAsync(
            HttpClient client,
            string endpoint,
            byte[] query,
            TaskCompletionSource<DnsResolutionResult?> winnerTcs,
            CancellationTokenSource dohCts)
        {
            var ct = dohCts.Token;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-message"));
                var content = new ByteArrayContent(query);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/dns-message");
                request.Content = content;

                using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return false;
                }

                var body = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                var parsedIps = ParseCleanIPv4List(body);
                if (parsedIps.Length > 0)
                {
                    var uriHost = new Uri(endpoint).Host;
                    if (winnerTcs.TrySetResult(new DnsResolutionResult(parsedIps, false, $"ok ({uriHost})")))
                    {
                        try { dohCts.Cancel(); }
                        catch (ObjectDisposedException) { }
                    }
                    return false;
                }

                return IsAuthoritativeNoDataResponse(body);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }

            return false;
        }

        public static bool IsKnownIspBlockIp(IPAddress address)
        {
            if (address is null)
            {
                return false;
            }

            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                return address.Equals(TurkTelekomBlockIPv6);
            }

            if (address.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            Span<byte> bytes = stackalloc byte[4];
            if (!address.TryWriteBytes(bytes, out _))
            {
                return false;
            }

            if (bytes[0] == 195 && bytes[1] == 175 && bytes[2] == 254 && (bytes[3] == 2 || bytes[3] == 3))
            {
                return true;
            }

            if (bytes[0] == 10 && bytes[1] == 10 && bytes[2] == 34 && bytes[3] >= 34 && bytes[3] <= 36)
            {
                return true;
            }

            return false;
        }

        public async Task<IPEndPoint?> ProbeWorkingDnsRedirectAsync(string host, CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var normalized = string.IsNullOrWhiteSpace(host) ? "discord.com" : host.Trim().TrimEnd('.');
            ushort queryId = (ushort)(((uint)Interlocked.Increment(ref _dnsQueryId) & 0xFFFFu) | 1u);
            byte[] query = BuildDnsQuery(normalized, queryId);

            using var raceCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            raceCts.CancelAfter(TimeSpan.FromMilliseconds(1200));

            var winnerTcs = new TaskCompletionSource<IPEndPoint?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tasks = new List<Task>(NonStandardUdpDnsEndpoints.Length);

            foreach (var endpoint in NonStandardUdpDnsEndpoints)
            {
                tasks.Add(ProbeSingleUdpDnsRedirectAsync(endpoint, query, queryId, winnerTcs, raceCts));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
            if (winnerTcs.Task.IsCompletedSuccessfully && winnerTcs.Task.Result is { } nonStdWinner)
            {
                return nonStdWinner;
            }

            using var fallbackCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            fallbackCts.CancelAfter(TimeSpan.FromMilliseconds(900));
            var fallbackTcs = new TaskCompletionSource<IPEndPoint?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var fallbackTasks = new List<Task>(StandardUdpDnsFallbackEndpoints.Length);
            foreach (var endpoint in StandardUdpDnsFallbackEndpoints)
            {
                fallbackTasks.Add(ProbeSingleUdpDnsRedirectAsync(endpoint, query, queryId, fallbackTcs, fallbackCts));
            }

            await Task.WhenAll(fallbackTasks).ConfigureAwait(false);
            return fallbackTcs.Task.IsCompletedSuccessfully ? fallbackTcs.Task.Result : null;
        }

        private static async Task ProbeSingleUdpDnsRedirectAsync(
            IPEndPoint endpoint,
            byte[] query,
            ushort expectedId,
            TaskCompletionSource<IPEndPoint?> winnerTcs,
            CancellationTokenSource raceCts)
        {
            var ct = raceCts.Token;
            try
            {
                using var udp = new UdpClient(AddressFamily.InterNetwork);
                await udp.SendAsync(query, endpoint, ct).ConfigureAwait(false);
                var response = await udp.ReceiveAsync(ct).ConfigureAwait(false);
                if (!response.RemoteEndPoint.Address.Equals(endpoint.Address))
                {
                    return;
                }

                var parsed = ParseCleanIPv4List(response.Buffer, expectedId);
                if (parsed.Length > 0 && winnerTcs.TrySetResult(endpoint))
                {
                    try { raceCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        public async Task<(bool IsClean, string Summary)> ProbeSystemDnsAsync(string host, CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (string.IsNullOrWhiteSpace(host))
            {
                return (false, "empty");
            }

            var normalized = host.Trim().TrimEnd('.');
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(TimeSpan.FromMilliseconds(1000));
                var addresses = await Dns.GetHostAddressesAsync(normalized, cts.Token).ConfigureAwait(false);
                if (addresses is null || addresses.Length == 0)
                {
                    return (false, "empty");
                }

                bool hasClean = false;
                for (int i = 0; i < addresses.Length; i++)
                {
                    if (!IsPoisonedOrInvalidIPv4(addresses[i]))
                    {
                        hasClean = true;
                        break;
                    }
                }

                if (hasClean)
                {
                    return (true, "clean");
                }

                return (false, "poisoned (ISP hijack IP)");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return (false, $"error ({ex.GetType().Name})");
            }
        }

        public void ClearCache()
        {
            _cache.Clear();
            _antiSanctionProxyIps.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try { _disposeCts.Cancel(); }
            catch (ObjectDisposedException) { }
            _disposeCts.Dispose();

            foreach (var client in _httpClients.Values)
            {
                client.Dispose();
            }

            lock (_splitDohLock)
            {
                _splitDohClient?.Dispose();
                _splitDohClient = null;
            }

            _httpClients.Clear();
            _inflight.Clear();
            _cache.Clear();
        }

        private static readonly string[] PrewarmHosts = new[]
        {
            "discord.com",
            "static.discord.com",
            "static-edge.discord.com",
            "gateway.discord.gg",
            "cdn.discordapp.com",
            "media.discordapp.net",
            "images-ext-1.discordapp.net",
            "latency.discord.media",
            "updates.discord.com",
            "stable.dl2.discordapp.net",
            "dl.discordapp.net",
            "sentry.io",
            "o64374.ingest.sentry.io",
            "cloudflare-ech.com"
        };

        public async Task PrewarmAsync(int backendSocksPort, CancellationToken token)
        {
            if (_disposed || backendSocksPort <= 0)
            {
                return;
            }

            var tasks = new List<Task>(PrewarmHosts.Length);
            foreach (var host in PrewarmHosts)
            {
                tasks.Add(ResolveIPv4Async(host, backendSocksPort, token));
            }

            try
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        private HttpClient GetOrCreateHttpClient(int backendSocksPort)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _httpClients.GetOrAdd(backendSocksPort, port =>
            {
                var handler = new SocketsHttpHandler
                {
                    ConnectTimeout = TimeSpan.FromMilliseconds(1800),
                    PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                    MaxConnectionsPerServer = 8
                };
                if (port > 0)
                {
                    handler.Proxy = new WebProxy($"socks5://127.0.0.1:{port}");
                    handler.UseProxy = true;
                }
                else
                {
                    handler.UseProxy = false;
                }
                return new HttpClient(handler, disposeHandler: true);
            });
        }
    }
}
