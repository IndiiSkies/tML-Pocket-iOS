package app.com.tmlpocket.core.runtime

import android.app.ActivityManager
import android.content.Context
import android.os.Build
import android.system.Os
import android.util.DisplayMetrics
import android.util.Log
import android.view.WindowManager
import app.com.tmlpocket.feature.installation.TouchDrawings
import app.com.tmlpocket.R
import app.com.tmlpocket.BuildConfig
import app.com.tmlpocket.core.platform.AndroidBridge
import app.com.tmlpocket.core.platform.NativeCoreClr
import app.com.tmlpocket.feature.launcher.LauncherSettings
import app.com.tmlpocket.feature.patches.PatchRepository
import app.com.tmlpocket.feature.renderers.AndroidRendererPluginPackageSource
import app.com.tmlpocket.feature.renderers.RendererLaunchEnvironment
import app.com.tmlpocket.feature.renderers.RendererPluginAssetStager
import app.com.tmlpocket.feature.renderers.RendererPluginRepository
import app.com.tmlpocket.feature.renderers.RendererSelection
import java.io.File
import org.json.JSONObject

object GameRuntime {
    const val THREAD_STACK_BYTES = 8L * 1024 * 1024
    private const val TAG = "tMLPocketCoreClr"
    private const val DIAGNOSTIC_PORT_FILE = "dotnet-diag.port"
    private const val DEFAULT_DIAGNOSTIC_PORTS = "127.0.0.1:9000,nosuspend,connect"
    private const val PERF_ENV_FILE = "dotnet-perf.env"
    private const val DEFAULT_AUDIO_SAMPLE_FRAMES = 1024
    private const val QHD_PLUS_MIN_DIMENSION = 1400
    private const val QHD_PLUS_DEFAULT_RENDER_PERCENT = 80
    private val PERF_ENV_KEY_REGEX = Regex("^(DOTNET_[A-Za-z0-9_]+|TML_(?:PERF_[A-Za-z0-9_]+|RENDER_RESOLUTION_PERCENT)|SDL_AUDIO_DEVICE_SAMPLE_FRAMES)$")
    private val PERF_ENV_VALUE_REGEX = Regex("^[A-Za-z0-9_.,:-]{1,128}$")
    private val HEX_VALUE_REGEX = Regex("^[0-9a-fA-F]{1,16}$")
    private val cryptoLoadLock = Any()
    private var cryptoLibraryLoaded = false

    fun launch(context: Context, arguments: Array<String>) {
        val strings = LauncherSettings(context).localizedContext()
        AndroidBridge.setStartupStatus(
            strings.getString(R.string.launch_ready),
            strings.getString(R.string.launch_prepare),
            -1,
        )
        val prepared = AssetBootstrap.prepare(context, arguments)
        loadAndroidCryptoProvider(prepared.runtimeRoot)
        setEnvironment("DOTNET_ROOT", prepared.runtimeRoot)
        setEnvironment("DOTNET_ROOT_ARM64", prepared.runtimeRoot)
        setEnvironment("HOME", prepared.userDataDirectory)
        setEnvironment("XDG_DATA_HOME", prepared.userDataDirectory)
        setEnvironment("XDG_CONFIG_HOME", prepared.userDataDirectory)
        setEnvironment("XDG_CACHE_HOME", context.cacheDir.absolutePath)
        setEnvironment("TMPDIR", context.cacheDir.absolutePath)
        // Android game launches do not require the debugger/profiler IPC endpoint.
        setEnvironment("DOTNET_EnableDiagnostics", "0")
        if (BuildConfig.DEBUG) {
            setEnvironment("DOTNET_HOST_TRACE", "1")
            setEnvironment("COREHOST_TRACE", "1")
        }
        setEnvironment("TML_ANDROID", "1")
        val patchRepository = PatchRepository(File(context.filesDir, "patches"))
        setEnvironment("TML_MOBILE_PATCHES", patchRepository.enabledBuiltinIds().joinToString(","))
        setEnvironment("TML_ANDROID_GAME_ROOT", prepared.workingDirectory)
        setEnvironment("TML_TMODLOADER_ASSEMBLY", prepared.tmlAssembly)
        setEnvironment("TML_ANDROID_CONTENT", prepared.contentDirectory)
        setEnvironment("TML_ANDROID_TERRARIA_ROOT", prepared.terrariaDirectory)
        setEnvironment("TML_MOBILE_CONTROL_ART", prepared.controlArtDirectory)
        setEnvironment("TML_LAYOUT_CONTROL_ART", prepared.layoutArtDirectory)
        setEnvironment("TML_DRAWN_CONTROL_ART", TouchDrawings.load(context).prepareGame(context, prepared.controlArtDirectory).absolutePath)
        setEnvironment("TML_ANDROID_CACHE", context.cacheDir.absolutePath)
        val preferences = LauncherSettings(context).read()
        setEnvironment("TML_CPU_SCHEDULING", preferences.optString("cpuScheduling", "system"))
        val gcConserveMemory = when (preferences.optString("managedMemoryMode")) {
            "balanced" -> "5"
            "aggressive" -> "7"
            else -> "0"
        }
        setEnvironment("DOTNET_GCConserveMemory", gcConserveMemory)
        // CoreCLR parses this setting as a hexadecimal byte count before creating managed threads.
        setEnvironment("DOTNET_Thread_DefaultStackSize", THREAD_STACK_BYTES.toString(16))
        val debugEnv = loadDebugPerfEnvOverrides(context)
        val vulkanPipelineCacheEnabled =
            debugEnv["TML_PERF_VULKAN_PIPELINE_CACHE"] != "0" &&
                Os.getenv("TML_PERF_VULKAN_PIPELINE_CACHE")?.trim() != "0"
        val vulkanPipelineCachePath =
            if (vulkanPipelineCacheEnabled) File(context.cacheDir, "vk_pipeline_cache.bin").absolutePath else "0"
        setEnvironment("TML_VULKAN_PIPELINE_CACHE", vulkanPipelineCachePath)
        configureDiagnostics(context, preferences)
        configureGcAndJit(context, preferences, debugEnv)
        configureXiaomiStartup(context, forStore = false)
        val renderResolution = resolveRenderResolutionPercent(context, preferences, debugEnv)
        setEnvironment("TML_RENDER_RESOLUTION_PERCENT", renderResolution.toString())
        setEnvironment("TML_FIXED_2400_1080", if (preferences.optBoolean("fixed1080p")) "1" else "0")
        setEnvironment("FNA_PLATFORM_BACKEND", "SDL2")
        setEnvironment("FNA3D_OPENGL_FORCE_ES3", "1")
        setEnvironment("FNA3D_FORCE_DRIVER", "OpenGL")
        setEnvironment("FNA3D_MOJOSHADER_PROFILE", "glsles3")
        applyRendererSelection(context, preferences)
        val rendererPlugin = preferences.optString("rendererPlugin", "native")
        val textureMemorySaving = preferences.optBoolean("textureMemorySaving") &&
            (rendererPlugin == "native" || rendererPlugin == "vulkan")
        setEnvironment("TML_TEXTURE_MEMORY_SAVING", if (textureMemorySaving) "1" else "0")
        setEnvironment("TML_ASTC_ORIGINALS_ON_DISK", if (textureMemorySaving && preferences.optBoolean("textureOriginalsOnDisk", true)) "1" else "0")
        if (textureMemorySaving) {
            val textureCache = File(context.cacheDir, "astc-6x6-v1")
            setEnvironment("TML_ASTC_CACHE", if (textureCache.isDirectory || textureCache.mkdirs()) textureCache.absolutePath else "")
        }
        setEnvironment("SDL_TOUCH_MOUSE_EVENTS", "0")
        setEnvironment("SDL_MOUSE_TOUCH_EVENTS", "0")
        val audioSampleFrames = resolveAudioSampleFrames(preferences, debugEnv)
        setEnvironment("SDL_AUDIODRIVER", "aaudio")
        setEnvironment("SDL_AUDIO_DEVICE_SAMPLE_FRAMES", audioSampleFrames.toString())
        Log.i(TAG, "Audio config: driver=aaudio, sampleFrames=$audioSampleFrames, renderResolution=$renderResolution%")

        check(NativeCoreClr.nativeChdir(prepared.workingDirectory) == 0) {
            "runtime: failed to change working directory to ${prepared.workingDirectory}"
        }

        Log.i(TAG, "Launching ${prepared.assemblyPath} with CoreCLR root ${prepared.runtimeRoot}")
        AndroidBridge.setStartupStatus(
            strings.getString(R.string.launch_entering),
            strings.getString(R.string.launch_waiting_frame),
            -1,
        )
        val result =
            NativeCoreClr.nativeLaunch(
                prepared.assemblyPath,
                prepared.arguments,
                prepared.runtimeRoot,
            )
        if (result != 0) {
            val detail = NativeCoreClr.nativeLastError().ifBlank { strings.getString(R.string.runtime_no_diagnostic) }
            val hint = recordStartupFailure(context, result, forStore = false)
            error(strings.getString(R.string.runtime_coreclr_failure, result, detail, hint))
        }
    }

    internal fun loadAndroidCryptoProvider(runtimeRoot: String) {
        synchronized(cryptoLoadLock) {
            if (cryptoLibraryLoaded) return

            val library = File(runtimeRoot, AssetBootstrap.ANDROID_CRYPTO_LIBRARY)
            check(library.isFile) { "Android crypto provider is missing: ${library.absolutePath}" }
            // Runtime archives extracted by older releases may still have writable libraries.
            Os.chmod(library.absolutePath, AssetBootstrap.cryptoLibraryMode)
            System.load(library.absolutePath)
            cryptoLibraryLoaded = true
            Log.i(TAG, "Loaded Android crypto provider")
        }
    }

    private fun setEnvironment(name: String, value: String) {
        check(NativeCoreClr.nativeSetEnv(name, value) == 0) { "runtime: failed to set $name" }
    }

    private val xiaomiBrands = setOf("xiaomi", "redmi", "poco")
    private fun isXiaomi() = Build.MANUFACTURER.trim().lowercase() in xiaomiBrands ||
        Build.BRAND.trim().lowercase() in xiaomiBrands

    private fun compatPrefs(context: Context, forStore: Boolean) =
        context.getSharedPreferences(if (forStore) "coreclr-store-compat" else "coreclr-game-compat", Context.MODE_PRIVATE)

    internal fun recordStartupFailure(context: Context, code: Int, forStore: Boolean): String {
        if (code != -2147450743 || !isXiaomi()) return "" // hostfxr CoreClrInitFailure
        val strings = LauncherSettings(context).localizedContext()
        val prefs = compatPrefs(context, forStore)
        val hint = if (prefs.getString("fingerprint", null) == Build.FINGERPRINT) {
            R.string.xiaomi_compat_failed
        } else {
            if (!prefs.edit().putString("fingerprint", Build.FINGERPRINT).commit()) return ""
            if (forStore) R.string.xiaomi_compat_store else R.string.xiaomi_compat_game
        }
        return if (BuildConfig.ANTUTU_COMPAT) strings.getString(hint)
            else strings.getString(hint) + " " + strings.getString(R.string.xiaomi_compat_download)
    }

    internal fun configureXiaomiStartup(context: Context, forStore: Boolean) {
        if (!isXiaomi() || compatPrefs(context, forStore).getString("fingerprint", null) != Build.FINGERPRINT) return
        setEnvironment("DOTNET_EnableDiagnostics", "0")
        setEnvironment("DOTNET_gcConcurrent", "0")
        setEnvironment("DOTNET_TieredCompilation", "0")
        setEnvironment("DOTNET_Thread_DefaultStackSize", "100000") // 1 MiB for CoreCLR-created threads
        Log.i(TAG, "Xiaomi CoreCLR startup profile enabled (store=$forStore, model=${Build.MODEL}, SDK=${Build.VERSION.SDK_INT}, managed thread stack=1 MiB)")
    }

    private fun configureDiagnostics(context: Context, preferences: JSONObject) {
        if (!BuildConfig.DEBUG) return
        val flagFile = File(context.cacheDir, DIAGNOSTIC_PORT_FILE)
        val enabledByPref = preferences.optBoolean("dotnetDiagnostics", false)
        if (!flagFile.isFile && !enabledByPref) return

        val fromFile = if (flagFile.isFile) {
            runCatching { flagFile.readText(Charsets.UTF_8).lineSequence().firstOrNull()?.trim().orEmpty() }
                .getOrDefault("")
        } else ""
        val configured = fromFile.ifBlank { preferences.optString("dotnetDiagnosticPorts", "").trim() }
        val ports = configured
            .takeIf { it.isNotEmpty() && it.length <= 256 && it.none { ch -> ch.code < 0x20 } }
            ?: DEFAULT_DIAGNOSTIC_PORTS

        setEnvironment("DOTNET_EnableDiagnostics", "1")
        setEnvironment("DOTNET_DiagnosticPorts", ports)
        Log.i(TAG, "CoreCLR diagnostics enabled: $ports")
    }

    private fun resolveRenderResolutionPercent(
        context: Context,
        preferences: JSONObject,
        debugEnv: Map<String, String>,
    ): Int {
        fun validScale(raw: Int?): Int? = raw?.takeIf { it in 50..100 && it % 5 == 0 }

        validScale(debugEnv["TML_RENDER_RESOLUTION_PERCENT"]?.toIntOrNull())?.let { return it }
        validScale(Os.getenv("TML_RENDER_RESOLUTION_PERCENT")?.trim()?.toIntOrNull())?.let { return it }
        if (preferences.has("renderResolutionPercent")) {
            return validScale(preferences.optInt("renderResolutionPercent", 100)) ?: 100
        }
        if (preferences.optBoolean("fixed1080p")) return 100
        val (width, height) = physicalDisplayDimensions(context)
        return if (minOf(width, height) >= QHD_PLUS_MIN_DIMENSION) QHD_PLUS_DEFAULT_RENDER_PERCENT else 100
    }

    private fun physicalDisplayDimensions(context: Context): Pair<Int, Int> {
        val windowManager = context.getSystemService(WindowManager::class.java)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            val bounds = windowManager?.currentWindowMetrics?.bounds
            if (bounds != null && bounds.width() > 0 && bounds.height() > 0) {
                return bounds.width() to bounds.height()
            }
        } else {
            val metrics = DisplayMetrics()
            @Suppress("DEPRECATION")
            windowManager?.defaultDisplay?.getRealMetrics(metrics)
            if (metrics.widthPixels > 0 && metrics.heightPixels > 0) {
                return metrics.widthPixels to metrics.heightPixels
            }
        }
        return context.resources.displayMetrics.let { it.widthPixels to it.heightPixels }
    }

    private fun resolveAudioSampleFrames(
        preferences: JSONObject,
        debugEnv: Map<String, String>,
    ): Int {
        fun validFrames(raw: Int?): Int? = raw?.takeIf { it in 256..4096 }

        return validFrames(debugEnv["SDL_AUDIO_DEVICE_SAMPLE_FRAMES"]?.toIntOrNull())
            ?: validFrames(Os.getenv("SDL_AUDIO_DEVICE_SAMPLE_FRAMES")?.trim()?.toIntOrNull())
            ?: validFrames(if (preferences.has("audioSampleFrames")) preferences.optInt("audioSampleFrames", DEFAULT_AUDIO_SAMPLE_FRAMES) else null)
            ?: DEFAULT_AUDIO_SAMPLE_FRAMES
    }

    private fun computeDefaultGcHeapHardLimitHex(context: Context): String? {
        val activityManager = context.getSystemService(ActivityManager::class.java) ?: return null
        val memInfo = ActivityManager.MemoryInfo()
        activityManager.getMemoryInfo(memInfo)
        val totalMem = memInfo.totalMem
        if (totalMem <= 0L) return null
        val mib = 1024L * 1024L
        val gib = 1024L * mib
        val limitBytes = if (totalMem >= 4L * gib) {
            minOf(totalMem * 55L / 100L, totalMem - 2L * gib, 6L * gib).coerceAtLeast(1536L * mib)
        } else {
            (totalMem * 50L / 100L).coerceAtLeast(512L * mib)
        }
        return limitBytes.toString(16)
    }

    private fun computeDefaultGcGen0SizeHex(context: Context): String? {
        val activityManager = context.getSystemService(ActivityManager::class.java) ?: return null
        val memInfo = ActivityManager.MemoryInfo()
        activityManager.getMemoryInfo(memInfo)
        val totalMem = memInfo.totalMem
        if (totalMem <= 0L) return null
        val gib = 1024L * 1024L * 1024L
        return when {
            totalMem >= 6L * gib -> "800000" // 8 MiB Gen0 floor (matches Snapdragon L3, prevents 465 KB micro-GC churn)
            totalMem >= 4L * gib -> "400000" // 4 MiB Gen0 floor
            else -> null
        }
    }

    private fun configureGcAndJit(context: Context, preferences: JSONObject, debugEnv: Map<String, String>) {
        val applied = linkedMapOf<String, String>()

        fun applySetting(envName: String, value: String) {
            setEnvironment(envName, value)
            applied[envName] = value
        }

        fun resolveBinaryFlag(envName: String, prefKey: String?, defaultValue: String?): String? {
            val debugValue = debugEnv[envName]
            if (debugValue == "0" || debugValue == "1") return debugValue
            val osValue = Os.getenv(envName)?.trim()
            if (osValue == "0" || osValue == "1") return osValue
            if (prefKey != null && preferences.has(prefKey)) {
                val prefRaw = preferences.opt(prefKey)
                when (prefRaw) {
                    is Boolean -> return if (prefRaw) "1" else "0"
                    is String -> if (prefRaw == "0" || prefRaw == "1") return prefRaw
                }
            }
            return defaultValue
        }

        val gcTuningEnabled = preferences.optBoolean("gcTuning", true)
        resolveBinaryFlag(
            "DOTNET_GCDynamicAdaptationMode",
            "dotnetGcDynamicAdaptationMode",
            if (gcTuningEnabled) "0" else null,
        )?.let { applySetting("DOTNET_GCDynamicAdaptationMode", it) }
        resolveBinaryFlag(
            "DOTNET_gcServer",
            "dotnetGcServer",
            if (gcTuningEnabled) "0" else null,
        )?.let { applySetting("DOTNET_gcServer", it) }
        resolveBinaryFlag(
            "DOTNET_gcConcurrent",
            "dotnetGcConcurrent",
            if (gcTuningEnabled) "1" else null,
        )?.let { applySetting("DOTNET_gcConcurrent", it) }

        // Android's Linux page-cache/zram accounting makes CoreCLR read ~95% system memory pressure
        // even with gigabytes available, shrinking Gen0 to ~558 KB and forcing panic Gen2 GCs.
        val heapHardLimitHex =
            debugEnv["DOTNET_GCHeapHardLimit"]?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: Os.getenv("DOTNET_GCHeapHardLimit")?.trim()?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: if (gcTuningEnabled) computeDefaultGcHeapHardLimitHex(context) else null
        if (heapHardLimitHex != null) {
            applySetting("DOTNET_GCHeapHardLimit", heapHardLimitHex)
        }
        val highMemPercentHex =
            debugEnv["DOTNET_GCHighMemPercent"]?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: Os.getenv("DOTNET_GCHighMemPercent")?.trim()?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: if (gcTuningEnabled) "62" else null // 0x62 = 98%
        if (highMemPercentHex != null) {
            applySetting("DOTNET_GCHighMemPercent", highMemPercentHex)
        }
        val gen0SizeHex =
            debugEnv["DOTNET_GCgen0size"]?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: Os.getenv("DOTNET_GCgen0size")?.trim()?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: if (gcTuningEnabled) computeDefaultGcGen0SizeHex(context) else null
        if (gen0SizeHex != null) {
            applySetting("DOTNET_GCgen0size", gen0SizeHex)
        }

        val jitTieredPgoEnabled = preferences.optBoolean("jitTieredPgo", true)
        resolveBinaryFlag(
            "DOTNET_TieredCompilation",
            "dotnetTieredCompilation",
            if (jitTieredPgoEnabled) "1" else null,
        )?.let { applySetting("DOTNET_TieredCompilation", it) }
        resolveBinaryFlag(
            "DOTNET_TieredPGO",
            "dotnetTieredPgo",
            if (jitTieredPgoEnabled) "1" else null,
        )?.let { applySetting("DOTNET_TieredPGO", it) }
        resolveBinaryFlag(
            "DOTNET_TC_QuickJitForLoops",
            "dotnetQuickJitForLoops",
            if (jitTieredPgoEnabled) "1" else null,
        )?.let { applySetting("DOTNET_TC_QuickJitForLoops", it) }

        val callThresholdHex =
            debugEnv["DOTNET_TC_CallCountThreshold"]?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: Os.getenv("DOTNET_TC_CallCountThreshold")?.trim()?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: if (jitTieredPgoEnabled && preferences.has("jitCallCountThreshold")) {
                    preferences.optInt("jitCallCountThreshold", 0)
                        .takeIf { it in 1..10000 }
                        ?.toString(16)
                } else {
                    null
                }
        if (callThresholdHex != null) {
            applySetting("DOTNET_TC_CallCountThreshold", callThresholdHex)
        }
        val callCountingDelayMs =
            debugEnv["DOTNET_TC_CallCountingDelayMs"]?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: Os.getenv("DOTNET_TC_CallCountingDelayMs")?.trim()?.takeIf { HEX_VALUE_REGEX.matches(it) }
                ?: if (jitTieredPgoEnabled) "0" else null
        if (callCountingDelayMs != null) {
            applySetting("DOTNET_TC_CallCountingDelayMs", callCountingDelayMs)
        }

        val gcLowLatency =
            resolveBinaryFlag("TML_PERF_GC_TUNING", "gcSustainedLowLatency", "0") ?: "0"
        applySetting("TML_PERF_GC_TUNING", gcLowLatency)

        for ((key, value) in debugEnv) {
            if (!applied.containsKey(key) &&
                key != "TML_RENDER_RESOLUTION_PERCENT" &&
                key != "SDL_AUDIO_DEVICE_SAMPLE_FRAMES") {
                applySetting(key, value)
            }
        }

        Log.i(
            TAG,
            "CoreCLR GC/JIT config: datas=${applied["DOTNET_GCDynamicAdaptationMode"] ?: "default"}, " +
                "server=${applied["DOTNET_gcServer"] ?: "default"}, " +
                "concurrent=${applied["DOTNET_gcConcurrent"] ?: "default"}, " +
                "heapHardLimit=${applied["DOTNET_GCHeapHardLimit"]?.let { "0x$it" } ?: "default"}, " +
                "highMemPct=${applied["DOTNET_GCHighMemPercent"]?.let { "0x$it" } ?: "default"}, " +
                "gen0Size=${applied["DOTNET_GCgen0size"]?.let { "0x$it" } ?: "default"}, " +
                "tiered=${applied["DOTNET_TieredCompilation"] ?: "default"}, " +
                "pgo=${applied["DOTNET_TieredPGO"] ?: "default"}, " +
                "quickJitLoops=${applied["DOTNET_TC_QuickJitForLoops"] ?: "default"}, " +
                "callThreshold=${applied["DOTNET_TC_CallCountThreshold"]?.let { "0x$it" } ?: "default"}, " +
                "callDelay=${applied["DOTNET_TC_CallCountingDelayMs"] ?: "default"}, " +
                "gcLowLatencyPatch=$gcLowLatency",
        )
    }

    private fun loadDebugPerfEnvOverrides(context: Context): Map<String, String> {
        if (!BuildConfig.DEBUG) return emptyMap()
        val file = File(context.cacheDir, PERF_ENV_FILE)
        if (!file.isFile) return emptyMap()

        val result = linkedMapOf<String, String>()
        runCatching {
            file.readLines(Charsets.UTF_8).forEach { rawLine ->
                val line = rawLine.trim()
                if (line.isEmpty() || line.startsWith("#")) return@forEach
                val eq = line.indexOf('=')
                if (eq <= 0) return@forEach
                val key = line.substring(0, eq).trim()
                val value = line.substring(eq + 1).trim()
                if (PERF_ENV_KEY_REGEX.matches(key) && PERF_ENV_VALUE_REGEX.matches(value)) {
                    result[key] = value
                } else {
                    Log.w(TAG, "Ignoring invalid $PERF_ENV_FILE entry for key=$key")
                }
            }
        }
        return result
    }

    private fun applyRendererSelection(context: Context, preferences: JSONObject) {
        val identity = preferences.optString("rendererPlugin", "native")
        if (identity == "native") {
            setEnvironment("TML_GLES_DISCARD_TARGETS", if (preferences.optBoolean("glesDiscardTargets")) "1" else "0")
            return
        }
        if (identity == RendererSelection.VULKAN) {
            setEnvironment("FNA3D_FORCE_DRIVER", "Vulkan")
            setEnvironment("SDL_GPU_DRIVER", "vulkan")
            setEnvironment("TML_VULKAN_GLES_FALLBACK", "1")
            setEnvironment("TML_VULKAN_DIAGNOSTICS", if (preferences.optBoolean("vulkanDiagnostics")) "1" else "0")
            Log.i(TAG, "Requesting SDL_GPU Vulkan with driver capability checks and GLES fallback")
            return
        }
        try {
            val repository = RendererPluginRepository(
                AndroidRendererPluginPackageSource(context),
                RendererPluginAssetStager(File(context.filesDir, "renderers")),
                android.os.Build.VERSION.SDK_INT,
                android.os.Build.SUPPORTED_ABIS.toList(),
            )
            val staged = repository.stage(identity)
            RendererLaunchEnvironment.forRenderer(staged).forEach { (name, value) ->
                setEnvironment(name, value)
            }
            Log.i(TAG, "Using renderer plugin $identity from ${staged.libraryDirectory.absolutePath}")
        } catch (failure: Throwable) {
            Log.e(TAG, "Renderer plugin $identity unavailable; using native OpenGL ES 3", failure)
            AndroidBridge.setStartupStatus(
                "使用系统渲染器",
                "所选渲染器不可用，已回退到 OpenGL ES 3：${failure.message ?: "未知错误"}",
                -1,
            )
        }
    }
}
