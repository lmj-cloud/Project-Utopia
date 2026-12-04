using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Timeline;

/// <summary>외부 원본을 변경하지 않고 Page2 전용 신호탄 후보를 만든다.</summary>
public static class Page2TraumaSoundBuilder
{
    private const string Root = "Assets/Gamemaster Audio - Pro Sound Collection/";
    private const string Folder = "Assets/UtopiaDemo/Page2/Audio";
    private const int Rate = 44100;
    [MenuItem("Utopia/Page2/Build and connect starter sound")]
    public static void BuildAndConnect()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.isDirty || scene.path != "Assets/Scenes/Page2.unity")
            throw new InvalidOperationException("저장된 Page2 편집 모드에서 실행하세요.");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/UtopiaDemo/Page2", "Audio");
        var starter = new float[Rate * 3 * 2];
        Mix(starter, "Guns_Weapons/Guns/gun_revolver_pistol_shot_01.wav", 0, .9f, -.25f);
        Write("S06_OutdoorStarter.wav", starter, false);
        string starterPath = Folder + "/S06_OutdoorStarter.wav";
        AssetDatabase.ImportAsset(starterPath);
        var starterClip = AssetDatabase.LoadAssetAtPath<AudioClip>(starterPath);
        if (starterClip == null) throw new InvalidOperationException("신호탄 WAV 임포트가 필요합니다.");
        Page2S06Adapter adapter = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var a in root.GetComponentsInChildren<Page2S06Adapter>(true)) adapter = a;
        }
        if (adapter == null) throw new InvalidOperationException("Page2 참조가 없습니다.");
        var adapterData = new SerializedObject(adapter);
        var starterSource = (AudioSource)adapterData.FindProperty("starterSound").objectReferenceValue;
        starterSource.clip = starterClip;
        starterSource.volume = .9f;
        var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>("Assets/UtopiaDemo/Page2/Timeline/Page2S06Presentation.playable");
        foreach (var track in timeline.GetOutputTracks())
        {
            if (track.name == "Approach Audio" || track.name == "Ringing Audio" || track.name == "Page2 • Visible gunfire") { track.muted = true; EditorUtility.SetDirty(track); }
            if (track.name != "Starter Audio") continue;
            foreach (var clip in track.GetClips())
            {
                ((AudioPlayableAsset)clip.asset).clip = starterClip;
                clip.start = 0;
                clip.duration = 3f;
                EditorUtility.SetDirty(clip.asset);
            }
            EditorUtility.SetDirty(track);
        }
        EditorUtility.SetDirty(timeline); AssetDatabase.SaveAssetIfDirty(timeline);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log("Page2 출발 신호 한 번을 Starter Audio에 연결했습니다.");
    }

    private static void Mix(float[] target, string relative, float seconds, float gain, float pan, float filter = 1f)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + relative);
        if (clip == null) throw new InvalidOperationException("실제 WAV 필요: " + relative);
        clip.LoadAudioData();
        var source = new float[clip.samples * clip.channels];
        if (!clip.GetData(source, 0)) throw new InvalidOperationException("PCM을 읽을 수 없습니다: " + relative);
        int start = Mathf.RoundToInt(seconds * Rate);
        int count = Mathf.RoundToInt(clip.length * Rate);
        float filtered = 0f;
        for (int f = 0; f < count; f++)
        {
            int index = Mathf.Min(clip.samples - 1, (int)((long)f * clip.frequency / Rate));
            float value = 0f;
            for (int c = 0; c < clip.channels; c++) value += source[index * clip.channels + c] / clip.channels;
            filtered += filter * (value - filtered);
            float edge = Mathf.Min(1f, Mathf.Min(f / (Rate * .005f), (count - 1 - f) / (Rate * .03f)));
            int at = ((start + f) % (target.Length / 2)) * 2;
            target[at] += filtered * gain * edge * Mathf.Sqrt((1f - pan) * .5f);
            target[at + 1] += filtered * gain * edge * Mathf.Sqrt((1f + pan) * .5f);
        }
    }

    private static void Write(string name, float[] samples, bool loop)
    {
        float peak = .001f;
        foreach (float s in samples) peak = Mathf.Max(peak, Mathf.Abs(s));
        using (var writer = new BinaryWriter(File.Create(Folder + "/" + name)))
        {
            int bytes = samples.Length * 2;
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)2);
            writer.Write(Rate); writer.Write(Rate * 4); writer.Write((short)4); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
            for (int i = 0; i < samples.Length; i++)
            {
                int f = i / 2, frames = samples.Length / 2;
                float edge = loop ? Mathf.Min(1f, Mathf.Min(f, frames - 1 - f) / (Rate * .01f)) : 1f;
                writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(samples[i] / peak * .9f * edge, -1f, 1f) * 32767));
            }
        }
    }
}
