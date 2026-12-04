using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

internal static class UtopiaUserSettings
{
    [Serializable]
    internal sealed class Values
    {
        public int version = 1;
        public float volume = 1f;
        public float mouseMultiplier = 1f;
        public bool fullscreen;
        public int width;
        public int height;
        public bool reduceTitleEffects;

        public Values Copy()
        {
            return (Values)MemberwiseClone();
        }
    }

    private static Values current;
    private static Values launchDefaults;
    public static float MouseSensitivity => Current.mouseMultiplier;
    public static Values Current => current ??= Defaults();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        current = null;
        launchDefaults = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        launchDefaults = CaptureDefaults();
        try
        {
            if (File.Exists(SettingsPath))
            {
                Values saved = JsonUtility.FromJson<Values>(UtopiaSaveFiles.Read(SettingsPath));
                if (IsValid(saved)) current = saved;
            }
        }
        catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException ||
            exception is UnauthorizedAccessException || exception is NotSupportedException)
        {
            Debug.LogWarning("사용자 설정을 읽을 수 없어 기본값을 사용합니다. " + exception.Message);
        }
        Apply(Current, File.Exists(SettingsPath));
    }

    private static string SettingsPath => Path.Combine(UtopiaSaveFiles.Root, "settings.json");

    public static Values Defaults()
    {
        return (launchDefaults ??= CaptureDefaults()).Copy();
    }

    private static Values CaptureDefaults()
    {
        Resolution desktop = Screen.currentResolution;
        return new Values
        {
            fullscreen = Screen.fullScreenMode != FullScreenMode.Windowed,
            width = Mathf.Max(640, desktop.width),
            height = Mathf.Max(360, desktop.height)
        };
    }

    public static List<Vector2Int> Modes(bool fullscreen)
    {
        var results = new List<Vector2Int>();
        Resolution desktop = Screen.currentResolution;
        foreach (Resolution mode in Screen.resolutions)
        {
            if (mode.width < 640 || mode.height < 360 ||
                (!fullscreen && (mode.width > desktop.width || mode.height > desktop.height)))
                continue;
            AddMode(results, mode.width, mode.height);
        }
        AddMode(results, desktop.width, desktop.height);
        if (results.Count == 0) results.Add(new Vector2Int(1280, 720));
        results.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        return results;
    }

    private static void AddMode(List<Vector2Int> modes, int width, int height)
    {
        if (width < 640 || height < 360) return;
        var resolution = new Vector2Int(width, height);
        if (!modes.Contains(resolution)) modes.Add(resolution);
    }

    public static bool TryApply(Values values, out string error)
    {
        error = null;
        if (!IsValid(values) || !Modes(values.fullscreen).Contains(new Vector2Int(values.width, values.height)))
        {
            error = "현재 디스플레이가 지원하는 해상도를 선택해 주세요.";
            return false;
        }
        try
        {
            UtopiaSaveFiles.Replace(SettingsPath, JsonUtility.ToJson(values, true),
                json => IsValid(JsonUtility.FromJson<Values>(json)));
            current = values.Copy();
            Apply(current, true);
            return true;
        }
        catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException ||
            exception is UnauthorizedAccessException || exception is NotSupportedException)
        {
            error = "설정을 적용할 수 없습니다. " + exception.Message;
            return false;
        }
    }

    private static bool IsValid(Values values)
    {
        return values != null && values.version == 1 &&
            values.volume >= 0f && values.volume <= 1f &&
            values.mouseMultiplier >= .25f && values.mouseMultiplier <= 3f &&
            values.width >= 640 && values.height >= 360;
    }

    private static void Apply(Values values, bool applyScreen)
    {
        AudioListener.volume = values.volume;
        Vector2Int size = new Vector2Int(values.width, values.height);
        if (!applyScreen || Application.isEditor || !Modes(values.fullscreen).Contains(size)) return;
        Screen.SetResolution(size.x, size.y, values.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }
}
