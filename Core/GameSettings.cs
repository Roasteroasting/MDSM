using System;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using MDSM.Audio;

namespace MDSM.Core;

public static class PlayerColors
{
    public static readonly (string Name, Color Color)[] Palette =
    {
        ("BLUE", new Color(52, 128, 224)),
        ("RED", new Color(216, 58, 58)),
        ("GREEN", new Color(62, 186, 84)),
        ("YELLOW", new Color(235, 200, 48)),
        ("PURPLE", new Color(156, 78, 214)),
        ("ORANGE", new Color(234, 132, 42)),
        ("CYAN", new Color(46, 198, 206)),
        ("PINK", new Color(228, 108, 172))
    };
    public static int Count => Palette.Length;
    public static byte Clamp(int index) => (byte)((index % Palette.Length + Palette.Length) % Palette.Length);
    public static Color Get(byte index) => Palette[index % Palette.Length].Color;
    public static string Name(byte index) => Palette[index % Palette.Length].Name;
}

public enum Difficulty { Peaceful, Easy, Normal, Hard }
public enum GameMode { Survival, Creative }
public enum PsxFilterMode { Off, Subtle, Classic, Authentic }

public sealed class GameSettings
{
    public const int MinimumFps = 5, MaximumFps = 360, DefaultFps = 60;
    public const int MinimumRenderDistance = 4, MaximumRenderDistance = 16, DefaultRenderDistance = 10;
    public const int MinimumFov = 50, MaximumFov = 110, DefaultFov = 75;
    public const int MinimumBiomeBlend = 0, MaximumBiomeBlend = 7, DefaultBiomeBlend = 5;
    public const float MinimumSensitivity = 0.2f, MaximumSensitivity = 3.0f, DefaultSensitivity = 1.0f;
    private int _fpsCap = DefaultFps;
    private int _renderDistance = DefaultRenderDistance;
    private int _fieldOfView = DefaultFov;
    private float _mouseSensitivity = DefaultSensitivity;
    public int FpsCap { get => _fpsCap; set => _fpsCap = Math.Clamp(value, MinimumFps, MaximumFps); }
    public int RenderDistance { get => _renderDistance; set => _renderDistance = Math.Clamp(value, MinimumRenderDistance, MaximumRenderDistance); }
    public int FieldOfView { get => _fieldOfView; set => _fieldOfView = Math.Clamp(value, MinimumFov, MaximumFov); }
    public float MouseSensitivity { get => _mouseSensitivity; set => _mouseSensitivity = float.IsFinite(value) ? Math.Clamp(value, MinimumSensitivity, MaximumSensitivity) : DefaultSensitivity; }
    public bool FancyGraphics { get; set; } = true;
    public bool UncappedFps { get; set; }
    public bool VSync { get; set; }
    public bool ViewBobbing { get; set; } = true;
    public bool SmoothLighting { get; set; }
    public bool LegacyVisualPrecision { get; set; }
    public bool SunShadows { get; set; } = true;
    public bool EnhancedWater { get; set; } = true;
    public bool PostProcessing { get; set; } = true;
    public bool RainAtmosphere { get; set; } = true;
    private PsxFilterMode _psxFilter = PsxFilterMode.Off;
    public PsxFilterMode PsxFilter { get => _psxFilter; set => _psxFilter = Enum.IsDefined(value) ? value : PsxFilterMode.Off; }
    private int _biomeBlendRadius = DefaultBiomeBlend;
    public int BiomeBlendRadius { get => _biomeBlendRadius; set => _biomeBlendRadius = Math.Clamp(value, MinimumBiomeBlend, MaximumBiomeBlend); }
    private float _brightness=.5f;
    public float Brightness { get=>_brightness;set=>_brightness=float.IsFinite(value)?Math.Clamp(value,0,1):.5f; }
    private float _masterVolume=.8f,_effectsVolume=1,_mobVolume=1,_interfaceVolume=1,_musicVolume=.65f;
    private static float ValidVolume(float value,float fallback)=>float.IsFinite(value)?Math.Clamp(value,0,1):fallback;
    public float MasterVolume { get=>_masterVolume;set=>_masterVolume=ValidVolume(value,.8f); }
    public float EffectsVolume { get=>_effectsVolume;set=>_effectsVolume=ValidVolume(value,1); }
    public float MobVolume { get=>_mobVolume;set=>_mobVolume=ValidVolume(value,1); }
    public float InterfaceVolume { get=>_interfaceVolume;set=>_interfaceVolume=ValidVolume(value,1); }
    public float MusicVolume { get=>_musicVolume;set=>_musicVolume=ValidVolume(value,.65f); }
    public float Volume(SoundCategory category)=>category==SoundCategory.Mobs?MobVolume:category==SoundCategory.Interface?InterfaceVolume:EffectsVolume;
    private Difficulty _difficulty = Difficulty.Normal;
    private GameMode _gameMode;
    public Difficulty Difficulty { get => _difficulty; set => _difficulty = Enum.IsDefined(value) ? value : Difficulty.Normal; }
    public GameMode GameMode { get => _gameMode; set => _gameMode = Enum.IsDefined(value) ? value : GameMode.Survival; }
    public double DamageMultiplier => Difficulty is Difficulty.Peaceful or Difficulty.Easy ? .5 : Difficulty == Difficulty.Hard ? 1.5 : 1;
    public int? EffectiveFps => UncappedFps ? null : FpsCap;
    public const int MaximumPlayerNameLength = 24;
    private Guid _playerId = Guid.NewGuid();
    private string _playerName = "PLAYER";
    private byte _playerColor;
    public Guid PlayerId { get => _playerId; set => _playerId = value == Guid.Empty ? Guid.NewGuid() : value; }
    public string PlayerName { get => _playerName; set => _playerName = SanitizePlayerName(value); }
    public byte PlayerColor { get => _playerColor; set => _playerColor = PlayerColors.Clamp(value); }
    public static string SanitizePlayerName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "PLAYER";
        Span<char> clean = stackalloc char[MaximumPlayerNameLength];
        int n = 0;
        foreach (char c in value.Trim())
        {
            if (c >= ' ' && c <= '~' && n < MaximumPlayerNameLength) clean[n++] = c;
        }
        string result = new string(clean[..n]).Trim();
        return result.Length == 0 ? "PLAYER" : result;
    }
}

public sealed class SettingsStore
{
    public string FilePath { get; }
    public string LoadError { get; private set; }
    public SettingsStore(string filePath) => FilePath = Path.GetFullPath(filePath);

    public GameSettings Load()
    {
        var settings = new GameSettings();
        LoadError = null;
        try
        {
            if (!File.Exists(FilePath)) return settings;
            using var file = File.OpenRead(FilePath);
            if (file.Length > 4096) throw new JsonException("Settings file is too large.");
            using var document = JsonDocument.Parse(file, new JsonDocumentOptions { MaxDepth = 8 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Expected settings object.");
            if (root.TryGetProperty("FpsCap", out var cap) && cap.TryGetInt32(out int value)) settings.FpsCap = value;
            if (root.TryGetProperty("RenderDistance", out var renderDist) && renderDist.TryGetInt32(out int rd)) settings.RenderDistance = rd;
            if (root.TryGetProperty("FieldOfView", out var fov) && fov.TryGetInt32(out int parsedFov)) settings.FieldOfView = parsedFov;
            if (root.TryGetProperty("FancyGraphics", out var fancy) && fancy.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.FancyGraphics = fancy.GetBoolean();
            if (root.TryGetProperty("UncappedFps", out var uncapped) && uncapped.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.UncappedFps = uncapped.GetBoolean();
            if (root.TryGetProperty("VSync", out var vsync) && vsync.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.VSync = vsync.GetBoolean();
            if(root.TryGetProperty("ViewBobbing",out var bobbing) && bobbing.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.ViewBobbing=bobbing.GetBoolean();
            if(root.TryGetProperty("SmoothLighting",out var smooth) && smooth.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.SmoothLighting=smooth.GetBoolean();
            if(root.TryGetProperty("LegacyVisualPrecision",out var precision) && precision.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.LegacyVisualPrecision=precision.GetBoolean();
            if(root.TryGetProperty("SunShadows",out var sunShadows) && sunShadows.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.SunShadows=sunShadows.GetBoolean();
            if(root.TryGetProperty("EnhancedWater",out var enhancedWater) && enhancedWater.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.EnhancedWater=enhancedWater.GetBoolean();
            if(root.TryGetProperty("PostProcessing",out var postProcessing) && postProcessing.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.PostProcessing=postProcessing.GetBoolean();
            if(root.TryGetProperty("RainAtmosphere",out var rainAtmosphere) && rainAtmosphere.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.RainAtmosphere=rainAtmosphere.GetBoolean();
            if(root.TryGetProperty("PsxFilter",out var psxFilter))
            {
                if(psxFilter.ValueKind==JsonValueKind.Number && psxFilter.TryGetInt32(out int psxInt) && Enum.IsDefined((PsxFilterMode)psxInt))
                    settings.PsxFilter=(PsxFilterMode)psxInt;
                else if(psxFilter.ValueKind==JsonValueKind.String && Enum.TryParse<PsxFilterMode>(psxFilter.GetString(),true,out var psxParsed) && Enum.IsDefined(psxParsed))
                    settings.PsxFilter=psxParsed;
            }
            if(root.TryGetProperty("BiomeBlendRadius",out var biomeBlend) && biomeBlend.TryGetInt32(out int parsedBlend))
                settings.BiomeBlendRadius=parsedBlend;
            // Mode/difficulty are active-world values, never application preferences.
            // Ignore obsolete JSON fields so they cannot override a loaded world.
            ReadVolume("MasterVolume",v=>settings.MasterVolume=v);ReadVolume("EffectsVolume",v=>settings.EffectsVolume=v);
            ReadVolume("MobVolume",v=>settings.MobVolume=v);ReadVolume("InterfaceVolume",v=>settings.InterfaceVolume=v);
            ReadVolume("MusicVolume",v=>settings.MusicVolume=v);
            ReadVolume("Brightness",v=>settings.Brightness=v);
            ReadVolume("MouseSensitivity",v=>settings.MouseSensitivity=v);
            if (root.TryGetProperty("PlayerId", out var pid) && pid.ValueKind == JsonValueKind.String && Guid.TryParse(pid.GetString(), out Guid parsedId) && parsedId != Guid.Empty)
                settings.PlayerId = parsedId;
            if (root.TryGetProperty("PlayerName", out var pname) && pname.ValueKind == JsonValueKind.String)
                settings.PlayerName = pname.GetString();
            if (root.TryGetProperty("PlayerColor", out var pcol) && pcol.TryGetInt32(out int parsedColor))
                settings.PlayerColor = PlayerColors.Clamp(parsedColor);
            void ReadVolume(string name,Action<float> assign)
            {if(root.TryGetProperty(name,out var element) && element.ValueKind==JsonValueKind.Number && element.TryGetSingle(out float volume))assign(volume);}
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            LoadError = "SETTINGS COULD NOT BE READ. USING DEFAULTS.";
            return new GameSettings();
        }
        return settings;
    }

    public void Save(GameSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, new { settings.FpsCap, settings.RenderDistance, settings.FieldOfView, settings.MouseSensitivity, settings.FancyGraphics,
                    settings.UncappedFps, settings.VSync, settings.ViewBobbing, settings.SmoothLighting, settings.LegacyVisualPrecision,
                    settings.SunShadows, settings.EnhancedWater, settings.PostProcessing, settings.RainAtmosphere, settings.PsxFilter, settings.BiomeBlendRadius, settings.Brightness,
                    settings.MasterVolume,settings.EffectsVolume,settings.MobVolume,settings.InterfaceVolume,settings.MusicVolume, settings.PlayerId, settings.PlayerName, settings.PlayerColor }, new JsonSerializerOptions { WriteIndented = true });
                file.Flush(true);
            }
            if (File.Exists(FilePath)) File.Replace(temporary, FilePath, null);
            else File.Move(temporary, FilePath);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
