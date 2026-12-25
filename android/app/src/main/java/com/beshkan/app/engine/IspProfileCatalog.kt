package com.beshkan.app.engine

import android.content.Context
import android.telephony.TelephonyManager
import com.beshkan.app.model.BypassStrategy
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL

data class IspNoiseRule(
    val type: String,
    val packet: String,
    val delay: String
)

data class IspProfile(
    val id: String,
    val nameFa: String,
    val nameEn: String,
    val shortName: String,
    val asns: IntArray,
    val mccMncs: Array<String>,
    val orgKeywords: Array<String>,
    val preferredStrategyIds: List<String>,
    val preferredAntiSanctionDns: List<String>,
    val preferredWarpPorts: IntArray,
    val preferredWarpPrefixes: List<String>,
    val warpNoises: List<IspNoiseRule>,
    val preferWarpInWarp: Boolean,
    val preferredMtprotoPorts: IntArray,
    val preferredDisguises: List<DisguiseKind>,
    val categoryTag: String = "home"
)

object IspProfileCatalog {
    @Volatile private var cachedIspId: String = "auto"
    @Volatile private var cachedTimeMs: Long = 0L

    val ALL_WARP_PORTS: IntArray = intArrayOf(
        500, 854, 859, 864, 878, 880, 890, 891, 894, 903, 908, 928, 934, 939, 942, 943, 945, 946,
        955, 968, 987, 988, 1002, 1010, 1014, 1018, 1070, 1074, 1180, 1387, 1701, 1843, 2371, 2408,
        2506, 3138, 3476, 3581, 3854, 4177, 4198, 4233, 4500, 5279, 5956, 7103, 7152, 7156, 7281,
        7559, 8319, 8742, 8854, 8886
    )

    val ALL_CONSUMER_WARP_PREFIXES: List<String> = listOf(
        "162.159.192", "162.159.195",
        "188.114.96", "188.114.97", "188.114.98", "188.114.99",
        "8.6.112", "8.34.70", "8.34.146", "8.35.211", "8.39.125", "8.39.204", "8.39.214", "8.47.69"
    )

    private val mobileStrictDisguises = listOf(
        DisguiseKind.QUIC, DisguiseKind.STUN, DisguiseKind.DNS, DisguiseKind.SIP, DisguiseKind.HEAVY
    )
    private val stunFirstDisguises = listOf(
        DisguiseKind.STUN, DisguiseKind.QUIC, DisguiseKind.DNS, DisguiseKind.SIP, DisguiseKind.HEAVY
    )
    private val defaultDisguises = listOf(
        DisguiseKind.QUIC, DisguiseKind.DNS, DisguiseKind.STUN, DisguiseKind.SIP, DisguiseKind.HEAVY
    )

    private val defaultNoise = listOf(
        IspNoiseRule("rand", "10-20", "10-16"),
        IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
    )

    val profiles: List<IspProfile> = listOf(
        IspProfile(
            id = "auto",
            nameFa = "تشخیص خودکار ISP",
            nameEn = "Auto-Detect ISP",
            shortName = "Auto",
            asns = intArrayOf(),
            mccMncs = emptyArray(),
            orgKeywords = emptyArray(),
            preferredStrategyIds = listOf("ir-universal", "ir-xray-frag-tls", "ir-sabanet-tlsminor", "ir-cellular-micro", "ir-home-shatel", "ir-xray-frag-micro"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "10.202.10.202", "185.55.226.26", "10.202.10.10"),
            preferredWarpPorts = intArrayOf(2408, 1701, 4500, 500, 894, 908),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.96", "188.114.97", "8.6.112", "8.34.70"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2096, 2083, 2053),
            preferredDisguises = defaultDisguises,
            categoryTag = "auto"
        ),
        IspProfile(
            id = "mci",
            nameFa = "همراه اول (MCI)",
            nameEn = "MCI (Hamrah Aval)",
            shortName = "MCI",
            asns = intArrayOf(197207),
            mccMncs = arrayOf("43211"),
            orgKeywords = arrayOf("mci", "mobile communication company of iran", "hamrah", "nakhl"),
            preferredStrategyIds = listOf("ir-cellular-tlsrec", "ir-aggressive", "ir-cellular-micro", "ir-xray-frag-micro", "ir-xray-frag-tls", "ir-cellular-disorder", "ir-domestic-lowttl"),
            preferredAntiSanctionDns = listOf("10.202.10.202", "10.202.10.102", "10.202.10.10", "78.157.42.100", "185.55.226.26"),
            preferredWarpPorts = intArrayOf(894, 908, 1701, 4500, 500, 2408),
            preferredWarpPrefixes = listOf("188.114.96", "188.114.97", "188.114.98", "162.159.195", "162.159.192", "8.34.146"),
            warpNoises = listOf(
                IspNoiseRule("rand", "12-28", "10-18"),
                IspNoiseRule("str", "GET", "8-14"),
                IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            ),
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2083, 2096),
            preferredDisguises = mobileStrictDisguises,
            categoryTag = "mobile"
        ),
        IspProfile(
            id = "irancell",
            nameFa = "ایرانسل (Irancell)",
            nameEn = "MTN Irancell",
            shortName = "Irancell",
            asns = intArrayOf(44244),
            mccMncs = arrayOf("43235"),
            orgKeywords = arrayOf("irancell", "mtn"),
            preferredStrategyIds = listOf("ir-cellular-disorder", "ir-cellular-tlsrec", "ir-cellular-micro", "ir-xray-frag-tls", "ir-xray-frag-micro", "ir-domestic-lowttl", "ir-universal"),
            preferredAntiSanctionDns = listOf("10.202.10.10", "10.202.10.11", "78.157.42.100", "185.55.226.26", "10.202.10.202"),
            preferredWarpPorts = intArrayOf(4500, 1701, 2408, 500, 908, 894),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.96", "188.114.99", "8.35.211", "8.39.125"),
            warpNoises = listOf(
                IspNoiseRule("rand", "16-32", "10-20"),
                IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "8-15")
            ),
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2053, 2096),
            preferredDisguises = stunFirstDisguises,
            categoryTag = "mobile"
        ),
        IspProfile(
            id = "rightel",
            nameFa = "رایتل (Rightel)",
            nameEn = "Rightel",
            shortName = "Rightel",
            asns = intArrayOf(57218),
            mccMncs = arrayOf("43220"),
            orgKeywords = arrayOf("rightel"),
            preferredStrategyIds = listOf("ir-tdlte", "ir-cellular-tlsrec", "ir-xray-frag-tls", "ir-cellular-micro", "ir-universal"),
            preferredAntiSanctionDns = listOf("10.202.10.10", "78.157.42.100", "185.55.226.26", "178.22.122.100"),
            preferredWarpPorts = intArrayOf(2408, 4500, 1701, 500, 894),
            preferredWarpPrefixes = listOf("162.159.192", "188.114.97", "162.159.195", "8.39.204"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2096),
            preferredDisguises = stunFirstDisguises,
            categoryTag = "mobile"
        ),
        IspProfile(
            id = "sabanet",
            nameFa = "صبانت (SabaNet)",
            nameEn = "SabaNet (ADSL / Fiber)",
            shortName = "SabaNet",
            asns = intArrayOf(39501, 48159),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("sabanet", "neda gostar", "nedagostar", "saba"),
            preferredStrategyIds = listOf("ir-xray-frag-tls", "ir-sabanet-tlsminor", "ir-xray-frag-micro", "ir-xray-frag-slow", "ir-fiber-origfake", "ir-adsl-disoob"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "185.55.226.26", "10.202.10.202", "178.22.122.100", "91.92.255.160"),
            preferredWarpPorts = intArrayOf(4500, 1701, 894, 908, 2408, 500),
            preferredWarpPrefixes = listOf("188.114.96", "188.114.97", "162.159.192", "162.159.195", "8.6.112", "8.34.70"),
            warpNoises = listOf(
                IspNoiseRule("rand", "14-28", "10-18"),
                IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "6-14")
            ),
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2083, 2096, 2053),
            preferredDisguises = mobileStrictDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "tci",
            nameFa = "مخابرات (TCI)",
            nameEn = "TCI (Mokhaberat / Fiber)",
            shortName = "TCI",
            asns = intArrayOf(58224),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("telecommunication company of iran", "tci", "mokhaberat", "iran telecom"),
            preferredStrategyIds = listOf("ir-home-shatel", "ir-xray-frag-tls", "ir-aggressive", "ir-sabanet-tlsminor", "ir-xray-frag-micro", "ir-universal"),
            preferredAntiSanctionDns = listOf("178.22.122.100", "185.51.200.2", "185.55.226.26", "10.202.10.202"),
            preferredWarpPorts = intArrayOf(2408, 1701, 4500, 500, 894),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.96", "188.114.97", "8.39.214", "8.47.69"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2053, 2083, 2096),
            preferredDisguises = mobileStrictDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "shatel",
            nameFa = "شاتل (Shatel)",
            nameEn = "Shatel",
            shortName = "Shatel",
            asns = intArrayOf(31549),
            mccMncs = arrayOf("43219", "43232"),
            orgKeywords = arrayOf("shatel", "aria shatel"),
            preferredStrategyIds = listOf("ir-home-shatel", "ir-xray-frag-tls", "ir-universal", "ir-asiatech-hiweb"),
            preferredAntiSanctionDns = listOf("85.15.1.14", "85.15.1.15", "78.157.42.100", "185.55.226.26"),
            preferredWarpPorts = intArrayOf(2408, 500, 1701, 4500),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.96", "8.6.112"),
            warpNoises = listOf(
                IspNoiseRule("rand", "8-18", "8-14"),
                IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-10")
            ),
            preferWarpInWarp = false,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2096, 2083, 2053),
            preferredDisguises = defaultDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "asiatech",
            nameFa = "آسیاتک (Asiatech)",
            nameEn = "Asiatech",
            shortName = "Asiatech",
            asns = intArrayOf(43754),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("asiatech"),
            preferredStrategyIds = listOf("ir-asiatech-hiweb", "ir-xray-frag-tls", "ir-fiber-origfake", "ir-universal"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "78.157.42.101", "185.55.226.26", "10.202.10.202"),
            preferredWarpPorts = intArrayOf(2408, 1701, 4500, 894, 500),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.97", "8.34.70"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2053, 2096),
            preferredDisguises = defaultDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "hiweb",
            nameFa = "های‌وب / پارس‌آنلاین",
            nameEn = "HiWeb / ParsOnline",
            shortName = "HiWeb",
            asns = intArrayOf(56402, 16322),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("hiweb", "dadeh gostar", "parsonline", "pars online"),
            preferredStrategyIds = listOf("ir-asiatech-hiweb", "ir-xray-frag-tls", "ir-sabanet-tlsminor", "ir-home-shatel", "ir-universal"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "10.202.10.10", "185.55.226.26", "10.202.10.202"),
            preferredWarpPorts = intArrayOf(2408, 4500, 1701, 500, 908),
            preferredWarpPrefixes = listOf("162.159.192", "188.114.96", "188.114.98", "8.34.146"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2083, 2096),
            preferredDisguises = defaultDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "pishgaman",
            nameFa = "پیشگامان (Pishgaman)",
            nameEn = "Pishgaman (ADSL / Fiber)",
            shortName = "Pishgaman",
            asns = intArrayOf(49100, 34918),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("pishgaman", "pishgaman toseeh"),
            preferredStrategyIds = listOf("ir-xray-frag-tls", "ir-fiber-origfake", "ir-sabanet-tlsminor", "ir-asiatech-hiweb", "ir-xray-frag-micro"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "185.55.226.26", "10.202.10.202", "178.22.122.100"),
            preferredWarpPorts = intArrayOf(2408, 1701, 4500, 894, 500),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.96", "188.114.97", "8.34.70"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2083, 2096),
            preferredDisguises = defaultDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "fanava",
            nameFa = "فن‌آوا (Fanava)",
            nameEn = "Fanava (ADSL / Fiber)",
            shortName = "Fanava",
            asns = intArrayOf(41881, 62442, 61036),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("fanava", "fanava group", "fava"),
            preferredStrategyIds = listOf("ir-xray-frag-tls", "ir-fiber-origfake", "ir-adsl-disoob", "ir-xray-frag-micro", "ir-universal"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "185.55.226.26", "10.202.10.202", "178.22.122.100"),
            preferredWarpPorts = intArrayOf(2408, 4500, 1701, 894, 500),
            preferredWarpPrefixes = listOf("162.159.192", "188.114.96", "188.114.97", "162.159.195", "8.6.112"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2053, 2096),
            preferredDisguises = defaultDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "respina",
            nameFa = "رسپینا / نکسون (Respina)",
            nameEn = "Respina (Fiber / Broadband)",
            shortName = "Respina",
            asns = intArrayOf(42337),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("respina", "nexfon"),
            preferredStrategyIds = listOf("ir-xray-frag-tls", "ir-adsl-disoob", "ir-sabanet-tlsminor", "ir-xray-frag-micro", "ir-xray-frag-slow"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "185.55.226.26", "10.202.10.202", "178.22.122.100"),
            preferredWarpPorts = intArrayOf(4500, 2408, 1701, 894, 908, 500),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.96", "188.114.97", "8.39.125"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2083, 2096),
            preferredDisguises = mobileStrictDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "afranet",
            nameFa = "افرانت (Afranet)",
            nameEn = "Afranet (Fiber / Broadband)",
            shortName = "Afranet",
            asns = intArrayOf(25184),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("afranet", "afra net"),
            preferredStrategyIds = listOf("ir-xray-frag-tls", "ir-adsl-disoob", "ir-fiber-origfake", "ir-xray-frag-micro", "ir-universal"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "185.55.226.26", "10.202.10.202", "178.22.122.100"),
            preferredWarpPorts = intArrayOf(2408, 4500, 1701, 894, 500),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.97", "8.34.146"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2053, 2096),
            preferredDisguises = defaultDisguises,
            categoryTag = "home"
        ),
        IspProfile(
            id = "mobinnet",
            nameFa = "مبین‌نت (MobinNet)",
            nameEn = "MobinNet (TD-LTE)",
            shortName = "MobinNet",
            asns = intArrayOf(50810),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("mobinnet", "mobin net"),
            preferredStrategyIds = listOf("ir-tdlte", "ir-cellular-tlsrec", "ir-xray-frag-tls", "ir-xray-frag-micro", "ir-domestic-lowttl", "ir-universal"),
            preferredAntiSanctionDns = listOf("10.202.10.202", "78.157.42.100", "185.55.226.26", "10.202.10.10"),
            preferredWarpPorts = intArrayOf(1701, 4500, 894, 2408, 500),
            preferredWarpPrefixes = listOf("188.114.96", "188.114.97", "162.159.195", "8.35.211"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2096),
            preferredDisguises = mobileStrictDisguises,
            categoryTag = "tdlte"
        ),
        IspProfile(
            id = "zitel",
            nameFa = "زیتل (Zitel)",
            nameEn = "Zitel (TD-LTE)",
            shortName = "Zitel",
            asns = intArrayOf(206065),
            mccMncs = emptyArray(),
            orgKeywords = arrayOf("zitel", "pasargad arian", "fanap"),
            preferredStrategyIds = listOf("ir-tdlte", "ir-cellular-tlsrec", "ir-xray-frag-tls", "ir-universal"),
            preferredAntiSanctionDns = listOf("78.157.42.100", "10.202.10.202", "185.55.226.26", "178.22.122.100"),
            preferredWarpPorts = intArrayOf(2408, 1701, 4500, 908, 500),
            preferredWarpPrefixes = listOf("162.159.192", "162.159.195", "188.114.97", "8.39.125"),
            warpNoises = defaultNoise,
            preferWarpInWarp = true,
            preferredMtprotoPorts = intArrayOf(443, 8443, 2053, 2096),
            preferredDisguises = defaultDisguises,
            categoryTag = "tdlte"
        )
    )

    fun getProfile(id: String?): IspProfile {
        if (id.isNullOrBlank()) return profiles.first()
        return profiles.firstOrNull { it.id.equals(id.trim(), ignoreCase = true) } ?: profiles.first()
    }

    fun mapAsnOrOrg(asn: Int, orgText: String): IspProfile {
        if (asn > 0) {
            profiles.firstOrNull { it.asns.contains(asn) }?.let { return it }
        }
        val norm = orgText.trim().lowercase()
        if (norm.isNotEmpty()) {
            profiles.firstOrNull { p -> p.orgKeywords.any { norm.contains(it) } }?.let { return it }
        }
        return profiles.first()
    }

    fun mapMccMnc(operatorCode: String, operatorName: String): IspProfile {
        val code = operatorCode.trim()
        if (code.isNotEmpty()) {
            profiles.firstOrNull { it.mccMncs.contains(code) }?.let { return it }
        }
        return mapAsnOrOrg(0, operatorName)
    }

    fun orderedStrategiesForIsp(ispId: String, isCellular: Boolean, lastWorkingId: String): List<BypassStrategy> {
        val profile = getProfile(ispId)
        val base = BypassCatalog.orderedStrategies(isCellular, lastWorkingId)
        val seen = linkedSetOf<String>()
        val result = mutableListOf<BypassStrategy>()
        if (lastWorkingId.isNotBlank()) {
            base.firstOrNull { it.id == lastWorkingId }?.let {
                if (seen.add(it.id)) result.add(it)
            }
        }
        for (pid in profile.preferredStrategyIds) {
            base.firstOrNull { it.id == pid }?.let {
                if (seen.add(it.id)) result.add(it)
            }
        }
        for (s in base) {
            if (seen.add(s.id)) result.add(s)
        }
        return result
    }

    fun invalidateCache() {
        cachedIspId = "auto"
        cachedTimeMs = 0L
    }

    suspend fun detectIsp(context: Context, isCellular: Boolean): IspProfile {
        val now = System.currentTimeMillis()
        if (now - cachedTimeMs < 5 * 60_000L && cachedIspId != "auto") {
            return getProfile(cachedIspId)
        }
        if (isCellular) {
            try {
                val tm = context.getSystemService(TelephonyManager::class.java)
                val code = tm?.networkOperator.orEmpty()
                val name = tm?.networkOperatorName.orEmpty()
                val matched = mapMccMnc(code, name)
                if (matched.id != "auto") {
                    cachedIspId = matched.id
                    cachedTimeMs = now
                    return matched
                }
            } catch (_: Exception) {
            }
        }
        return withContext(Dispatchers.IO) {
            try {
                val conn = (URL("http://ip-api.com/json/?fields=as,isp,org").openConnection() as HttpURLConnection).apply {
                    connectTimeout = 1800
                    readTimeout = 1800
                    setRequestProperty("User-Agent", "Beshkan/0.4.0")
                }
                val body = conn.inputStream.bufferedReader().use { it.readText() }
                conn.disconnect()
                val o = JSONObject(body)
                val asField = o.optString("as", "")
                val orgText = "$asField ${o.optString("isp", "")} ${o.optString("org", "")}"
                val asn = parseAsnNumber(asField)
                val matched = mapAsnOrOrg(asn, orgText)
                if (matched.id != "auto") {
                    cachedIspId = matched.id
                    cachedTimeMs = System.currentTimeMillis()
                }
                matched
            } catch (_: Exception) {
                profiles.first()
            }
        }
    }

    private fun parseAsnNumber(raw: String): Int {
        val idx = raw.indexOf("AS", ignoreCase = true)
        if (idx < 0) return 0
        var end = idx + 2
        while (end < raw.length && raw[end].isDigit()) end++
        return raw.substring(idx + 2, end).toIntOrNull() ?: 0
    }
}
