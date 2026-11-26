using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Timeline;

/// <summary>외부 원본을 변경하지 않고 Page2 전용 신호탄 후보와 전장 환청 믹스를 만든다.</summary>
public static class Page2TraumaSoundBuilder
{
    private const string Root = "Assets/Gamemaster Audio - Pro Sound Collection/";
    private const string Folder = "Assets/UtopiaDemo/Page2/Audio";
    private const int Rate = 44100;
    private static readonly HashSet<string> Used = new HashSet<string>();

    [MenuItem("Utopia/Page2/Build and connect trauma sound mix")]
    public static void BuildAndConnect()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/Scenes/Page2.unity")
            throw new InvalidOperationException("Page2 편집 모드에서 실행하세요.");
        // 사용자가 현재 미저장 변경과 함께 저장하는 것을 승인한 작업에서만 호출한다.
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/UtopiaDemo/Page2", "Audio");
        Used.Clear();
        var starter = new float[Rate * 3 * 2];
        Mix(starter, "Guns_Weapons/Guns/gun_revolver_pistol_shot_01.wav", 0, .9f, -.25f);
        Write("S06_OutdoorStarter.wav", starter, false);
        var war = new float[Rate * 24 * 2];
        for (int i = 0; i < 6; i++) Mix(war, "Explosion_Fire_Gas/fire_burning_flames_crackle_loop_01.wav", i * 4, .045f, .1f, .15f);
        string[] guns = { "gun_rifle_shot_01.wav", "gun_rifle_shot_02.wav", "gun_pistol_shot_02.wav", "gun_semi_auto_rifle_shot_00_automatic_preview_01.wav" };
        for (int i = 0; i < 12; i++) Mix(war, "Guns_Weapons/Guns/" + guns[i % guns.Length], .9f + i * 1.9f, .18f, i % 2 == 0 ? -.65f : .55f, .55f);
        for (int i = 0; i < 3; i++) Mix(war, "Guns_Weapons/Guns/gun_machinegun_auto_heavy_shot_00_automatic_preview_01.wav", 3.2f + i * 7.1f, .17f, i % 2 == 0 ? .7f : -.7f, .4f);
        for (int i = 0; i < 9; i++) Mix(war, "Guns_Weapons/Bullets/bullet_flyby_0" + (i % 3 + 1) + ".wav", .45f + i * 2.6f, .17f, i % 2 == 0 ? -.85f : .85f, .9f);
        for (int i = 0; i < 4; i++) Mix(war, "Explosion_Fire_Gas/explosion_far_distant_0" + (i % 3 + 1) + ".wav", 2f + i * 6.6f, .23f, i % 2 == 0 ? -.4f : .4f, .12f);
        Mix(war, "Explosion_Fire_Gas/explosion_deep_low_1.wav", 7.2f, .15f, .2f, .1f);
        for (int i = 0; i < 4; i++) Mix(war, "Electricity_Hums/radio_walkie_talkie_static_0" + (i % 3 + 1) + ".wav", 1f + i * 5.7f, .15f, i % 2 == 0 ? .5f : -.5f, .5f);
        Mix(war, "Electricity_Hums/radio_tv_electronic_static_03.wav", 4.5f, .1f, -.2f);
        Mix(war, "Electricity_Hums/radio_tv_electronic_static_08.wav", 16.8f, .1f, .2f);
        Mix(war, "Metal/metal_sheet_impacts_01.wav", 6.1f, .09f, -.7f);
        Mix(war, "Metal/metal_sheet_impacts_03.wav", 15.1f, .09f, .7f);
        Mix(war, "Voice/Human Male B/voice_male_b_battle_shout_long_01.wav", 13.2f, .05f, -.4f, .35f);
        Mix(war, "Voice/Human Male B/voice_male_b_battle_shout_long_03.wav", 21.4f, .05f, .5f, .35f);
        Mix(war, "Voice/Human Male B/voice_male_b_breath_pant_01.wav", 5.5f, .06f, 0f);
        // 단일 이명은 주연에서 물러나 낮은 레벨의 잔류 성분으로만 남긴다.
        for (int f = 0; f < Rate * 24; f++)
        {
            float tone = Mathf.Sin(2f * Mathf.PI * 1100f * f / Rate) * .018f;
            war[f * 2] += tone; war[f * 2 + 1] += tone;
        }
        Write("S06_SubjectiveBattlefieldLoop.wav", war, true);
        AssetDatabase.Refresh();
        var starterClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/S06_OutdoorStarter.wav");
        var mixClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/S06_SubjectiveBattlefieldLoop.wav");
        if (starterClip == null || mixClip == null) throw new InvalidOperationException("새 WAV 임포트가 필요합니다.");
        Page2S06Adapter adapter = null; Page2TraumaPerspective perspective = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var a in root.GetComponentsInChildren<Page2S06Adapter>(true)) adapter = a;
            foreach (var a in root.GetComponentsInChildren<Page2TraumaPerspective>(true)) perspective = a;
            foreach (var gun in root.GetComponentsInChildren<Page2GunfireSequence>(true))
            {
                var gunData = new SerializedObject(gun);
                gunData.FindProperty("gunshot").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Guns_Weapons/Guns/gun_pistol_shot_02.wav");
                gunData.FindProperty("shotVolume").floatValue = .12f;
                gunData.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        if (adapter == null || perspective == null) throw new InvalidOperationException("Page2 참조가 없습니다.");
        var adapterData = new SerializedObject(adapter);
        var starterSource = (AudioSource)adapterData.FindProperty("starterSound").objectReferenceValue;
        starterSource.clip = starterClip;
        starterSource.volume = .9f;
        var viewData = new SerializedObject(perspective);
        ((AudioSource)viewData.FindProperty("tinnitus").objectReferenceValue).clip = mixClip;
        var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>("Assets/UtopiaDemo/Page2/Timeline/Page2S06Presentation.playable");
        foreach (var track in timeline.GetOutputTracks())
        {
            if (track.name == "Approach Audio") { track.muted = true; EditorUtility.SetDirty(track); }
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
        File.WriteAllText(Folder + "/SOUND-SOURCES.txt", "Signal pistol is a revolver-shot candidate, not a verified athletics starter recording.\nOriginal asset files unchanged.\n" + string.Join("\n", Used));
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log("Page2 trauma sound mix: " + Used.Count + " original WAV sources; starter 3s, subjective stereo loop 24s.");
    }

    private static void Mix(float[] target, string relative, float seconds, float gain, float pan, float filter = 1f)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + relative);
        if (clip == null) throw new InvalidOperationException("실제 WAV 필요: " + relative);
        clip.LoadAudioData();
        var source = new float[clip.samples * clip.channels];
        if (!clip.GetData(source, 0)) throw new InvalidOperationException("PCM을 읽을 수 없습니다: " + relative);
        Used.Add(Root + relative);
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
