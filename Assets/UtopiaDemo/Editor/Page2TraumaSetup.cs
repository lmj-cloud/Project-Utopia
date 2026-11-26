using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Timeline;
using Unity.Cinemachine;

/// <summary>기존 Page2의 지정된 연출에만 1인칭·이명 참조를 연결한다. 공통 코드와 원본 S06은 변경하지 않는다.</summary>
public static class Page2TraumaSetup
{
    [MenuItem("Utopia/Page2/Apply first-person trauma presentation")]
    public static void Apply()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/Scenes/Page2.unity" || scene.isDirty)
            throw new InvalidOperationException("저장된 Page2 씬을 편집 모드로 단독 열고 실행하세요. 미저장 변경은 자동 저장하지 않습니다.");
        Page2StoryController story = null;
        Page2S06Adapter adapter = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var candidate in root.GetComponentsInChildren<Page2StoryController>(true)) story = candidate;
            foreach (var candidate in root.GetComponentsInChildren<Page2S06Adapter>(true)) adapter = candidate;
        }
        if (story == null || adapter == null) throw new InvalidOperationException("Page2 Story/S06 참조가 없습니다.");
        var storyData = new SerializedObject(story);
        var adapterData = new SerializedObject(adapter);
        var player = Read<PlayerController>(storyData, "player");
        var playerCamera = Read<PlayerCameraController>(storyData, "playerCamera");
        var animator = Read<PlayerAnimatorController>(storyData, "playerAnimator").CombatAnimator;
        var ringSource = Read<AudioSource>(adapterData, "ringing");
        var output = Read<Camera>(storyData, "healthCamera");
        var head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head == null || ringSource.clip == null || output.GetComponent<CinemachineBrain>() == null)
            throw new InvalidOperationException("머리 뼈/이명 AudioClip/출력 Brain이 필요합니다.");
        var effects = story.GetComponent<Page2TraumaPerspective>();
        if (effects == null) effects = story.gameObject.AddComponent<Page2TraumaPerspective>();
        var cameraTransform = Child(story.transform, "CM_Page2TraumaFirstPerson");
        if (cameraTransform == null)
        {
            cameraTransform = new GameObject("CM_Page2TraumaFirstPerson").transform;
            cameraTransform.SetParent(story.transform, false);
        }
        var camera = cameraTransform.GetComponent<CinemachineCamera>();
        if (camera == null) camera = cameraTransform.gameObject.AddComponent<CinemachineCamera>();
        camera.Priority = 0;
        var lens = camera.Lens; lens.FieldOfView = 72f; lens.NearClipPlane = .025f; camera.Lens = lens;
        var soundTransform = Child(story.transform, "TraumaTinnitus");
        if (soundTransform == null)
        {
            soundTransform = new GameObject("TraumaTinnitus").transform;
            soundTransform.SetParent(story.transform, false);
        }
        var sound = soundTransform.GetComponent<AudioSource>();
        if (sound == null) sound = soundTransform.gameObject.AddComponent<AudioSource>();
        var battleMix = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/UtopiaDemo/Page2/Audio/S06_SubjectiveBattlefieldLoop.wav");
        sound.clip = battleMix != null ? battleMix : ringSource.clip;
        sound.playOnAwake = false; sound.loop = true;
        sound.spatialBlend = 0f; sound.volume = 0f;
        sound.outputAudioMixerGroup = ringSource.outputAudioMixerGroup;
        var data = new SerializedObject(effects);
        Set(data, "playerCamera", playerCamera); Set(data, "health", player.GetComponent<PlayerStatus>());
        Set(data, "head", head); Set(data, "playerRoot", player.transform);
        Set(data, "brain", output.GetComponent<CinemachineBrain>()); Set(data, "firstPersonCamera", camera);
        Set(data, "tinnitus", sound);
        Set(data, "melee", player.GetComponent<PlayerMeleeCombat>());
        Set(data, "consciousness", ConfigureConsciousness(story.transform, output));
        data.FindProperty("impactGain").floatValue = .12f;
        data.FindProperty("collapsePeakGain").floatValue = .75f;
        var renderers = player.GetComponentsInChildren<Renderer>(true);
        var array = data.FindProperty("occludingRenderers"); array.arraySize = renderers.Length;
        for (int i = 0; i < renderers.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
        data.ApplyModifiedPropertiesWithoutUndo();
        Set(storyData, "traumaPerspective", effects); storyData.ApplyModifiedPropertiesWithoutUndo();
        Set(adapterData, "traumaPerspective", effects); adapterData.ApplyModifiedPropertiesWithoutUndo();
        // S06 첫 White Fade도 끈다. 후속 패배 암전 Track은 유지한다.
        var sequence = Read<Capstone.Direction.DirectionSequence>(adapterData, "sequence");
        var sequenceData = new SerializedObject(sequence); Set(sequenceData, "screen", null); sequenceData.ApplyModifiedPropertiesWithoutUndo();
        Mute("Assets/UtopiaDemo/Page2/Timeline/Page2S06Presentation.playable",
            "Trauma overlay Alpha", "Fade / Blink Alpha", "Ringing Audio");
        Mute("Assets/UtopiaDemo/Page2/Timeline/Page2GlitchStunned.playable", "Glitch color / opacity", "Fade / Blink Alpha");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static T Read<T>(SerializedObject data, string name) where T : UnityEngine.Object
    {
        var value = data.FindProperty(name).objectReferenceValue as T;
        if (value == null) throw new InvalidOperationException("필수 참조 누락: " + name);
        return value;
    }
    private static Page2ConsciousnessFade ConfigureConsciousness(Transform parent, Camera output)
    {
        var canvasTransform = Child(parent, "ConsciousnessCanvas");
        if (canvasTransform == null)
        {
            canvasTransform = new GameObject("ConsciousnessCanvas", typeof(RectTransform), typeof(Canvas)).transform;
            canvasTransform.SetParent(parent, false);
        }
        var canvas = canvasTransform.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var controller = canvasTransform.GetComponent<Page2ConsciousnessFade>();
        if (controller == null) controller = canvasTransform.gameObject.AddComponent<Page2ConsciousnessFade>();
        var upper = Lid(canvasTransform, "UpperEyelid");
        var lower = Lid(canvasTransform, "LowerEyelid");
        var volumeTransform = Child(parent, "ConsciousnessBlur");
        if (volumeTransform == null)
        {
            volumeTransform = new GameObject("ConsciousnessBlur", typeof(UnityEngine.Rendering.Volume)).transform;
            volumeTransform.SetParent(parent, false);
        }
        var volume = volumeTransform.GetComponent<UnityEngine.Rendering.Volume>();
        volume.isGlobal = true; volume.priority = 90; volume.weight = 0;
        const string profilePath = "Assets/UtopiaDemo/Page2/Page2ConsciousnessProfile.asset";
        var profile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(profilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);
            var focus = profile.Add<UnityEngine.Rendering.Universal.DepthOfField>(true);
            focus.mode.Override(UnityEngine.Rendering.Universal.DepthOfFieldMode.Gaussian);
            focus.gaussianStart.Override(0f); focus.gaussianEnd.Override(.75f);
            focus.gaussianMaxRadius.Override(1.5f); focus.highQualitySampling.Override(true);
            AssetDatabase.AddObjectToAsset(focus, profile);
            EditorUtility.SetDirty(profile); AssetDatabase.SaveAssetIfDirty(profile);
        }
        volume.sharedProfile = profile;
        var cameraData = output.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (cameraData == null) throw new InvalidOperationException("출력 카메라의 URP Data가 없습니다.");
        cameraData.renderPostProcessing = true;
        cameraData.requiresDepthTexture = true;
        var settings = new SerializedObject(controller);
        Set(settings, "upperLid", upper); Set(settings, "lowerLid", lower); Set(settings, "blur", volume);
        settings.ApplyModifiedPropertiesWithoutUndo();
        controller.Restore();
        return controller;
    }

    private static RectTransform Lid(Transform parent, string name)
    {
        var child = Child(parent, name);
        if (child == null)
        {
            child = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image)).transform;
            child.SetParent(parent, false);
        }
        var image = child.GetComponent<UnityEngine.UI.Image>();
        image.color = Color.black; image.raycastTarget = false;
        return (RectTransform)child;
    }
    private static Transform Child(Transform parent, string name)
    {
        foreach (Transform child in parent) if (child.name == name) return child;
        return null;
    }
    private static void Set(SerializedObject data, string name, UnityEngine.Object value)
    {
        data.FindProperty(name).objectReferenceValue = value;
    }
    private static void Mute(string path, params string[] names)
    {
        var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
        foreach (var track in timeline.GetOutputTracks())
        {
            if (Array.IndexOf(names, track.name) < 0) continue;
            track.muted = true;
            EditorUtility.SetDirty(track);
        }
        EditorUtility.SetDirty(timeline);
        AssetDatabase.SaveAssetIfDirty(timeline);
    }

    [MenuItem("Utopia/Page2/Apply slow impact and eyelid timing")]
    public static void ApplySlowTiming()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/Scenes/Page2.unity" || scene.isDirty)
            throw new InvalidOperationException("저장된 Page2 편집 모드에서 실행하세요.");
        Page2TraumaPerspective view = null; Page2StoryController story = null;
        var sources = new System.Collections.Generic.List<AudioSource>();
        foreach (var root in scene.GetRootGameObjects())
        {
            sources.AddRange(root.GetComponentsInChildren<AudioSource>(true));
            foreach (var candidate in root.GetComponentsInChildren<Page2TraumaPerspective>(true)) view = candidate;
            foreach (var candidate in root.GetComponentsInChildren<Page2StoryController>(true)) story = candidate;
        }
        if (view == null || story == null) throw new InvalidOperationException("Page2 필수 연결 누락");
        var settings = new SerializedObject(view);
        var array = settings.FindProperty("slowedAudio"); array.arraySize = sources.Count;
        for (int i = 0; i < sources.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = sources[i];
        settings.ApplyModifiedPropertiesWithoutUndo();
        var storySettings = new SerializedObject(story);
        storySettings.FindProperty("defeatPlaybackSpeed").floatValue = .45f;
        var wrapper = Read<PageTimelineSequence>(storySettings, "defeatTimeline");
        wrapper.Director.timeUpdateMode = UnityEngine.Playables.DirectorUpdateMode.UnscaledGameTime;
        storySettings.ApplyModifiedPropertiesWithoutUndo();
        var timeline = (TimelineAsset)wrapper.Director.playableAsset;
        timeline.fixedDuration = 14f;
        foreach (var track in timeline.GetOutputTracks())
        {
            foreach (var clip in track.GetClips())
            {
                if (track.name == "Boxing Defeat" && clip.animationClip != null)
                {
                    clip.timeScale = .45;
                    clip.duration = (clip.animationClip.length - clip.clipIn) / clip.timeScale;
                }
                else clip.duration = 14f;
            }
            EditorUtility.SetDirty(track);
        }
        var fade = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/UtopiaDemo/Page2/Timeline/Page2BoxingDefeat_Fade.anim");
        var curve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(13.16f, 0), new Keyframe(14, 1));
        AnimationUtility.SetEditorCurve(fade, EditorCurveBinding.FloatCurve("", typeof(CanvasGroup), "m_Alpha"), curve);
        EditorUtility.SetDirty(fade); AssetDatabase.SaveAssetIfDirty(fade);
        EditorUtility.SetDirty(timeline); AssetDatabase.SaveAssetIfDirty(timeline);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
    }
}
