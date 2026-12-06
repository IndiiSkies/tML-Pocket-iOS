using System.Reflection;

namespace MobileLauncher.Ios;

/// <summary>
/// Static runtime bridge called directly from Cecil-patched tModLoader/ReLogic assemblies
/// in iOS No-JIT (interpreter) mode, eliminating all MonoMod bootstrap detours.
/// </summary>
public static class IosNoJitBridge
{
    public delegate void DisplayModeResolver(ref int width, ref int height, ref bool fullscreen);

    private const BindingFlags Flags =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private static Assembly? _gameAssembly;
    private static string? _contentRoot;
    private static string? _originalGameDir;
    private static Action<string>? _openUrl;
    private static Action<string>? _showToast;
    private static Func<string?>? _getClipboard;
    private static Action<string>? _setClipboard;
    private static Action<bool>? _setImeVisible;
    private static Action? _pumpEvents;
    private static DisplayModeResolver? _resolveDisplayMode;
    private static bool _warnedMapShrink;

    // Cached reflection handles for Terraria.Main mapTarget Jetsam cleanup.
    private static FieldInfo? _clearMapField;
    private static FieldInfo? _mapTargetField;
    private static FieldInfo? _initMapField;
    private static FieldInfo? _maxTilesXField;
    private static FieldInfo? _maxTilesYField;
    private static FieldInfo? _textureMaxWidthField;
    private static FieldInfo? _textureMaxHeightField;
    private static bool _mapFieldsResolved;

    public static void Configure(
        string contentRoot,
        string originalGameDir,
        Action<string>? openUrl,
        Action<string>? showToast,
        Func<string?>? getClipboard,
        Action<string>? setClipboard,
        Action<bool>? setImeVisible,
        Action? pumpEvents,
        DisplayModeResolver? resolveDisplayMode)
    {
        _contentRoot = contentRoot;
        _originalGameDir = originalGameDir;
        _openUrl = openUrl;
        _showToast = showToast;
        _getClipboard = getClipboard;
        _setClipboard = setClipboard;
        _setImeVisible = setImeVisible;
        _pumpEvents = pumpEvents;
        _resolveDisplayMode = resolveDisplayMode;
        _warnedMapShrink = false;
        _mapFieldsResolved = false;
    }

    public static void AttachGameAssembly(Assembly gameAssembly)
    {
        _gameAssembly = gameAssembly ?? throw new ArgumentNullException(nameof(gameAssembly));
        _mapFieldsResolved = false;
    }

    public static void Reset()
    {
        _gameAssembly = null;
        _contentRoot = null;
        _originalGameDir = null;
        _openUrl = null;
        _showToast = null;
        _getClipboard = null;
        _setClipboard = null;
        _setImeVisible = null;
        _pumpEvents = null;
        _resolveDisplayMode = null;
        _mapFieldsResolved = false;
        _clearMapField = null;
        _mapTargetField = null;
        _initMapField = null;
        _maxTilesXField = null;
        _maxTilesYField = null;
        _textureMaxWidthField = null;
        _textureMaxHeightField = null;
    }

    public static void InstallVerifierStartup()
    {
        var game = _gameAssembly;
        var content = _contentRoot ?? Environment.GetEnvironmentVariable("TML_ANDROID_CONTENT");
        if (game is null || string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        var verifier = game.GetType("Terraria.ModLoader.Engine.InstallVerifier", throwOnError: false);
        if (verifier is null)
        {
            return;
        }

        var distribution = verifier.GetField("DistributionPlatform", Flags);
        if (distribution is not null && distribution.FieldType.IsEnum)
        {
            distribution.SetValue(null, Enum.Parse(distribution.FieldType, "GoG"));
        }

        var vanillaExePath = verifier.GetField("vanillaExePath", Flags);
        var parent = Directory.GetParent(content)?.FullName ?? content;
        vanillaExePath?.SetValue(null, Path.Combine(parent, "Terraria.exe"));
        Console.WriteLine($"[iOS No-JIT] Using validated Terraria resources: {content}");
    }

    public static void SteamedWrapsInitialize()
    {
        var workshop = _gameAssembly?.GetType("Terraria.Social.Steam.SteamedWraps", throwOnError: false);
        if (workshop is null)
        {
            return;
        }

        foreach (string propName in new[] { "SteamClient", "SteamAvailable" })
        {
            workshop.GetProperty(propName, Flags)?.SetValue(null, false);
        }

        workshop.GetMethod("InitializeModTags", Flags, null, Type.EmptyTypes, null)?.Invoke(null, null);
        Console.WriteLine("[iOS No-JIT] Offline workshop metadata initialized; desktop Steam API disabled.");
    }

    public static void InitTMLContentManager(object? mainInstance)
    {
        if (mainInstance is null)
        {
            return;
        }

        var game = _gameAssembly ?? mainInstance.GetType().Assembly;
        var contentDirectory = _contentRoot ?? Environment.GetEnvironmentVariable("TML_ANDROID_CONTENT");
        if (string.IsNullOrWhiteSpace(contentDirectory))
        {
            throw new InvalidOperationException("No Terraria Content directory configured for iOS No-JIT mode.");
        }

        var mainType = game.GetType("Terraria.Main", throwOnError: false);
        if (mainType?.GetField("dedServ", Flags)?.GetValue(null) is true)
        {
            return;
        }

        var contentProperty = mainInstance.GetType().GetProperty("Content", Flags)
            ?? throw new NotSupportedException("Terraria.Main has no Content manager property.");
        var previous = contentProperty.GetValue(mainInstance)
            ?? throw new NotSupportedException("Terraria.Main Content manager has not been initialized.");
        var provider = previous.GetType().GetProperty("ServiceProvider", Flags)!.GetValue(previous);
        var managerType = game.GetType("Terraria.ModLoader.Engine.TMLContentManager", throwOnError: true)!;

        // Check tML's own override Content directory (original install dir first, then CWD).
        string? localOverrideDir = null;
        if (!string.IsNullOrWhiteSpace(_originalGameDir))
        {
            string candidate = Path.Combine(_originalGameDir, "Content");
            if (Directory.Exists(Path.Combine(candidate, "Images")))
            {
                localOverrideDir = Path.GetFullPath(candidate);
            }
        }
        if (localOverrideDir is null)
        {
            string cwdCandidate = Path.GetFullPath("Content");
            if (Directory.Exists(Path.Combine(cwdCandidate, "Images")))
            {
                localOverrideDir = cwdCandidate;
            }
        }

        object? overrides = localOverrideDir is not null
            ? Activator.CreateInstance(managerType, Flags, null, new[] { provider, localOverrideDir, null }, null)
            : null;
        var manager = Activator.CreateInstance(
            managerType, Flags, null, new[] { provider, Path.GetFullPath(contentDirectory), overrides }, null);
        contentProperty.SetValue(mainInstance, manager);
    }

    public static void OpenToUrl(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            _openUrl?.Invoke(url);
        }
    }

    public static void OpenFolder(string? _)
    {
        _showToast?.Invoke("请使用启动器管理游戏文件");
    }

    public static void ResolveDisplayMode(ref int width, ref int height, ref bool fullscreen)
    {
        _resolveDisplayMode?.Invoke(ref width, ref height, ref fullscreen);
    }

    public static void PumpEvents()
    {
        _pumpEvents?.Invoke();
    }

    public static string GetClipboardText() => _getClipboard?.Invoke() ?? string.Empty;

    public static void SetClipboardText(string? text) => _setClipboard?.Invoke(text ?? string.Empty);

    public static void SetImeVisible(bool visible) => _setImeVisible?.Invoke(visible);

    public static void LogIgnoredError(string site, Exception? exception)
    {
        Console.WriteLine($"[iOS No-JIT] Ignoring desktop-only {site} failure: {exception?.Message}");
    }

    public static void OnBeforeDrawToMap(object? mainInstance)
    {
        if (mainInstance is null)
        {
            return;
        }

        EnsureMapFields(mainInstance.GetType());
        if (_clearMapField?.GetValue(null) is not true)
        {
            return;
        }

        if (_mapTargetField?.GetValue(mainInstance) is Array mapTargets)
        {
            foreach (object? entry in mapTargets)
            {
                if (entry is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
            Array.Clear(mapTargets);
        }

        if (_initMapField?.GetValue(null) is Array initMap)
        {
            Array.Clear(initMap);
        }
    }

    public static void OnAfterCheckMap(object? mainInstance, int i, int j)
    {
        if (mainInstance is null)
        {
            return;
        }

        EnsureMapFields(mainInstance.GetType());
        if (_mapTargetField?.GetValue(mainInstance) is not Array mapTargets ||
            mapTargets.Rank != 2 ||
            i < 0 || j < 0 ||
            i >= mapTargets.GetLength(0) || j >= mapTargets.GetLength(1))
        {
            return;
        }

        object? target = mapTargets.GetValue(i, j);
        if (target is null)
        {
            return;
        }

        int maxTilesX = (int)(_maxTilesXField?.GetValue(null) ?? 0);
        int maxTilesY = (int)(_maxTilesYField?.GetValue(null) ?? 0);
        int chunkW = (int)(_textureMaxWidthField?.GetValue(null) ?? 0);
        int chunkH = (int)(_textureMaxHeightField?.GetValue(null) ?? 0);
        if (maxTilesX <= 0 || maxTilesY <= 0 || chunkW <= 0 || chunkH <= 0)
        {
            return;
        }

        int expectedW = Math.Clamp(maxTilesX - (i * chunkW), 1, chunkW);
        int expectedH = Math.Clamp(maxTilesY - (j * chunkH), 1, chunkH);
        Type targetType = target.GetType();
        if (targetType.GetProperty("Width", Flags)?.GetValue(target) is not int currentW ||
            targetType.GetProperty("Height", Flags)?.GetValue(target) is not int currentH ||
            (currentW <= expectedW && currentH <= expectedH))
        {
            return;
        }

        try
        {
            object? graphicsDevice = targetType.GetProperty("GraphicsDevice", Flags)?.GetValue(target);
            object? format = targetType.GetProperty("Format", Flags)?.GetValue(target);
            object? depthFormat = targetType.GetProperty("DepthStencilFormat", Flags)?.GetValue(target);
            object? multiSample = targetType.GetProperty("MultiSampleCount", Flags)?.GetValue(target);
            object? usage = targetType.GetProperty("RenderTargetUsage", Flags)?.GetValue(target);
            if (graphicsDevice is null || format is null || depthFormat is null || multiSample is null || usage is null)
            {
                return;
            }

            object? resized = Activator.CreateInstance(
                targetType,
                new[] { graphicsDevice, expectedW, expectedH, false, format, depthFormat, multiSample, usage });
            if (resized is not null)
            {
                mapTargets.SetValue(resized, i, j);
                if (target is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            if (!_warnedMapShrink)
            {
                _warnedMapShrink = true;
                Console.WriteLine($"[iOS No-JIT] Skipped mapTarget edge shrink: {ex.Message}");
            }
        }
    }

    private static void EnsureMapFields(Type mainType)
    {
        if (_mapFieldsResolved)
        {
            return;
        }

        _clearMapField = mainType.GetField("clearMap", Flags);
        _mapTargetField = mainType.GetField("mapTarget", Flags);
        _initMapField = mainType.GetField("initMap", Flags);
        _maxTilesXField = mainType.GetField("maxTilesX", Flags);
        _maxTilesYField = mainType.GetField("maxTilesY", Flags);
        _textureMaxWidthField = mainType.GetField("textureMaxWidth", Flags);
        _textureMaxHeightField = mainType.GetField("textureMaxHeight", Flags);
        _mapFieldsResolved = true;
    }
}
