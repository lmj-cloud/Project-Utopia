using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

internal static class UtopiaCheckpoints
{
    public const string Page1Start = "p1.start";
    public const string Page1Awake = "p1.awake";
    public const string Page1Door = "p1.door";
    public const string Page2Arrival = "p2.arrival";
    public const string Page2Family = "p2.family";
    public const string Page2Bout = "p2.bout";
    public const string Page3Memory = "p3.memory";
    public const string Page3Car = "p3.car";
    public const string Page4Hospital = "p4.hospital";
    public const string Page4Training = "p4.training";
    public const string Page4Exit = "p4.exit";

    public static string Scene(string checkpoint)
    {
        switch (checkpoint)
        {
            case Page1Start:
            case Page1Awake:
            case Page1Door: return "Page1";
            case Page2Arrival:
            case Page2Family:
            case Page2Bout: return "Page2";
            case Page3Memory:
            case Page3Car: return "Page3";
            case Page4Hospital:
            case Page4Training:
            case Page4Exit: return "Page4";
            default: return null;
        }
    }

    public static bool IsEntry(string checkpoint)
    {
        return checkpoint == Page1Start || checkpoint == Page2Arrival ||
            checkpoint == Page3Memory || checkpoint == Page4Hospital;
    }

    public static string Describe(string checkpoint)
    {
        switch (checkpoint)
        {
            case Page1Start: return "처음부터";
            case Page1Awake: return "기상 완료";
            case Page1Door: return "현관 출발 준비";
            case Page2Arrival: return "경기장 도착";
            case Page2Family: return "가족 발견 · 링 입장";
            case Page2Bout: return "경기 시작";
            case Page3Memory: return "회상 시작";
            case Page3Car: return "가족 퇴장 · 차량으로 이동";
            case Page4Hospital: return "병실 도착";
            case Page4Training: return "훈련장 · 남은 훈련";
            case Page4Exit: return "훈련 완료 · 출구로 이동";
            default: return "알 수 없는 체크포인트";
        }
    }
}

[Serializable]
internal sealed class UtopiaSaveData
{
    public int schemaVersion = UtopiaSlotStore.SchemaVersion;
    public int slot;
    public long lastPlayedUtc;
    public long lastSavedUtc;
    public double playSeconds;
    public string scene;
    public string checkpoint;
    public bool completed;
    // Unity의 인라인 JSON 직렬화는 null 참조에도 기본 객체를 쓰므로 유무를 별도로 기록한다.
    public bool hasPlayer;
    public bool hasMissions;
    public UtopiaPlayerSave player;
    public List<string> storyFlags = new();
    public List<AffinityDataStore.CheckpointValue> affinity = new();
    public MissionController.CheckpointState missions;
    public int tutorialStep;
}

[Serializable]
internal sealed class UtopiaPlayerSave
{
    public Vector3 position;
    public Quaternion rotation;
    public Quaternion cameraRotation;
    public PlayerStatus.StatusSnapshot status;
    public PlayerEquipmentKind equipment;
    public int selectedQuickSlot = -1;
    public List<UtopiaItemSave> stacks = new();
    public List<UtopiaItemSave> quickSlots = new();
    public List<WeaponAssaultRifle.AmmoSnapshot> ammo = new();
}

[Serializable]
internal sealed class UtopiaItemSave
{
    public string id;
    public int index;
    public int quantity;
}

internal enum UtopiaSlotState { Empty, Ready, Backup, Damaged, Incompatible }

internal sealed class UtopiaSlotInfo
{
    public int Index { get; }
    public UtopiaSlotState State { get; }
    public UtopiaSaveData Data { get; }
    public string Problem { get; }
    public bool CanLoad => State == UtopiaSlotState.Ready || State == UtopiaSlotState.Backup;

    public UtopiaSlotInfo(int index, UtopiaSlotState state, UtopiaSaveData data = null, string problem = null)
    {
        Index = index;
        State = state;
        Data = data;
        Problem = problem;
    }
}

internal static class UtopiaSaveFiles
{
    private static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);

    public static string Root
    {
        get
        {
#if UNITY_EDITOR
            string testRoot = Environment.GetEnvironmentVariable("UTOPIA_EDITOR_TEST_SAVE_ROOT");
            if (!string.IsNullOrEmpty(testRoot)) return Path.GetFullPath(testRoot);
#endif
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-utopia-save-root" && Path.IsPathRooted(args[i + 1]))
                    return Path.GetFullPath(args[i + 1]);
            }
            return Path.Combine(Application.persistentDataPath, "Utopia");
        }
    }

    public static string Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length <= 0 || stream.Length > 1024 * 1024)
            throw new InvalidDataException("파일 크기가 올바르지 않습니다.");
        using var reader = new StreamReader(stream, utf8, false);
        return reader.ReadToEnd();
    }

    // 임시 파일은 대상과 같은 디렉터리에 있고 검증 뒤에만 정상본을 교체한다.
    public static void Replace(string path, string json, Func<string, bool> validate, string backup = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + ".tmp";
        try
        {
            byte[] bytes = utf8.GetBytes(json);
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (!validate(Read(temporary))) throw new InvalidDataException("임시 파일 검증에 실패했습니다.");
            if (File.Exists(path)) File.Replace(temporary, path, backup, true);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

internal static class UtopiaSlotStore
{
    public const int SlotCount = 8;
    public const int SchemaVersion = 1;
    private static readonly object gate = new();
    private static string SlotPath(int index)
    {
        if (index < 1 || index > SlotCount) throw new ArgumentOutOfRangeException(nameof(index));
        return Path.Combine(UtopiaSaveFiles.Root, "Saves",
            "slot-" + index.ToString("00", CultureInfo.InvariantCulture) + ".json");
    }

    [Serializable]
    private sealed class Envelope
    {
        public int schemaVersion;
        public string sha256;
        public string payload;
    }

    public static UtopiaSlotInfo Read(int index)
    {
        lock (gate)
        {
            return ReadLocked(index);
        }
    }

    private static UtopiaSlotInfo ReadLocked(int index)
    {
        string path = SlotPath(index);
        // 삭제 표식이 생긴 뒤 전원이 끊겨도 남은 백업이 사용자 슬롯으로 부활하지 않는다.
        if (File.Exists(path + ".deleted")) return new UtopiaSlotInfo(index, UtopiaSlotState.Empty);
        bool exists = File.Exists(path);
        bool hasBackup = File.Exists(path + ".bak");
        if (!exists && !hasBackup && !File.Exists(path + ".tmp"))
            return new UtopiaSlotInfo(index, UtopiaSlotState.Empty);

        bool incompatible = false;
        if (exists && ReadFile(path, index, out UtopiaSaveData data, out incompatible))
            return new UtopiaSlotInfo(index, UtopiaSlotState.Ready, data);
        if (incompatible)
            return new UtopiaSlotInfo(index, UtopiaSlotState.Incompatible, null, "이 버전에서 읽을 수 없는 형식입니다.");
        if (hasBackup && ReadFile(path + ".bak", index, out UtopiaSaveData backup, out incompatible))
            return new UtopiaSlotInfo(index, UtopiaSlotState.Backup, backup, "원본이 손상되어 검증된 백업을 사용합니다.");
        if (incompatible)
            return new UtopiaSlotInfo(index, UtopiaSlotState.Incompatible, null, "백업의 형식이 현재 버전과 호환되지 않습니다.");
        return new UtopiaSlotInfo(index, UtopiaSlotState.Damaged, null, "파일과 백업을 읽을 수 없습니다.");
    }

    public static bool TryWrite(UtopiaSaveData data, bool isNew, out string error)
    {
        lock (gate)
        {
            try
            {
                error = null;
                if (data == null) throw new InvalidDataException("저장 데이터가 없습니다.");
                string path = SlotPath(data.slot);
                UtopiaSlotInfo prior = ReadLocked(data.slot);
                if (isNew ? prior.State != UtopiaSlotState.Empty : !prior.CanLoad)
                {
                    error = isNew ? "이 파일을 먼저 삭제해 주세요." : "저장 가능한 정상 파일이 없습니다.";
                    return false;
                }
                if (File.Exists(path + ".deleted"))
                {
                    DeleteDataFiles(path);
                    File.Delete(path + ".deleted");
                }

                data.lastSavedUtc = DateTime.UtcNow.Ticks;
                data.hasPlayer = data.player != null;
                data.hasMissions = data.missions != null;
                string payload = JsonUtility.ToJson(data);
                var envelope = new Envelope
                {
                    schemaVersion = SchemaVersion,
                    sha256 = Digest(payload),
                    payload = payload
                };
                // 손상된 원본을 교체할 때 정상 백업을 원본의 손상 내용으로 바꾸지 않는다.
                string backup = prior.State == UtopiaSlotState.Ready ? path + ".bak" : null;
                UtopiaSaveFiles.Replace(path, JsonUtility.ToJson(envelope, true),
                    json => TryDecode(json, data.slot, out _, out _), backup);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException ||
                exception is ArgumentException || exception is NotSupportedException)
            {
                error = "저장할 수 없습니다. " + exception.Message;
                return false;
            }
        }
    }

    public static bool TryDelete(int index, out string error)
    {
        lock (gate)
        {
            string path = SlotPath(index);
            try
            {
                UtopiaSaveFiles.Replace(path + ".deleted", "{\"deleted\":true}", json => json == "{\"deleted\":true}");
                DeleteDataFiles(path);
                File.Delete(path + ".deleted");
                error = null;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException ||
                exception is ArgumentException || exception is NotSupportedException)
            {
                error = "파일 정리를 완료하지 못했습니다. " + exception.Message;
                return false;
            }
        }
    }

    private static void DeleteDataFiles(string path)
    {
        File.Delete(path + ".tmp");
        File.Delete(path + ".bak");
        File.Delete(path);
    }

    private static bool ReadFile(string path, int index, out UtopiaSaveData data, out bool incompatible)
    {
        try
        {
            return TryDecode(UtopiaSaveFiles.Read(path), index, out data, out incompatible);
        }
        catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException ||
            exception is ArgumentException || exception is NotSupportedException)
        {
            data = null;
            incompatible = false;
            return false;
        }
    }

    private static bool TryDecode(string json, int index, out UtopiaSaveData data, out bool incompatible)
    {
        incompatible = false;
        data = null;
        var file = JsonUtility.FromJson<Envelope>(json);
        if (file == null) return false;
        if (file.schemaVersion != SchemaVersion)
        {
            incompatible = file.schemaVersion > 0;
            return false;
        }
        if (string.IsNullOrEmpty(file.payload) || !string.Equals(file.sha256, Digest(file.payload), StringComparison.Ordinal))
            return false;
        data = JsonUtility.FromJson<UtopiaSaveData>(file.payload);
        if (data != null && data.schemaVersion != SchemaVersion)
        {
            incompatible = true;
            return false;
        }
        if (data != null)
        {
            if (!data.hasPlayer) data.player = null;
            if (!data.hasMissions) data.missions = null;
        }
        return Validate(data, index);
    }

    private static string Digest(string payload)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-", "");
    }

    private static bool Validate(UtopiaSaveData data, int index)
    {
        if (data == null || data.slot != index || UtopiaCheckpoints.Scene(data.checkpoint) == null ||
            UtopiaCheckpoints.Scene(data.checkpoint) != data.scene || data.lastSavedUtc <= 0 ||
            data.lastSavedUtc > DateTime.MaxValue.Ticks || data.lastPlayedUtc < 0 ||
            data.lastPlayedUtc > DateTime.MaxValue.Ticks || double.IsNaN(data.playSeconds) ||
            double.IsInfinity(data.playSeconds) || data.playSeconds < 0 || data.playSeconds > TimeSpan.MaxValue.TotalSeconds ||
            (data.completed && data.checkpoint != UtopiaCheckpoints.Page4Exit) || data.tutorialStep < 0 ||
            data.tutorialStep > 1000 || data.storyFlags == null || data.storyFlags.Count > 1024 ||
            (data.affinity != null && data.affinity.Count > 256))
            return false;

        UtopiaPlayerSave player = data.player;
        if (player == null) return UtopiaCheckpoints.IsEntry(data.checkpoint);
        if (!Finite(player.position.x) || !Finite(player.position.y) || !Finite(player.position.z) ||
            !RotationValid(player.rotation) || !RotationValid(player.cameraRotation) ||
            player.status == null || !Finite(player.status.health) || player.status.health <= 0 ||
            !Finite(player.status.stamina) || player.status.stamina < 0 ||
            !Enum.IsDefined(typeof(PlayerEquipmentKind), player.equipment) ||
            player.selectedQuickSlot < -1 || player.selectedQuickSlot >= PlayerInventory.EquippedSlotCount ||
            player.ammo == null || player.ammo.Count > 2 ||
            !ItemsValid(player.stacks, 512, true) || !ItemsValid(player.quickSlots, PlayerInventory.EquippedSlotCount, false))
            return false;

        var weapons = new HashSet<WeaponName>();
        foreach (WeaponAssaultRifle.AmmoSnapshot ammo in player.ammo)
        {
            if (ammo == null || !Enum.IsDefined(typeof(WeaponName), ammo.weaponName) ||
                !weapons.Add(ammo.weaponName) || ammo.magazine < 0 || ammo.reserve < 0)
                return false;
        }
        return true;
    }

    private static bool ItemsValid(List<UtopiaItemSave> items, int maxIndex, bool needsQuantity)
    {
        if (items == null || items.Count > maxIndex) return false;
        var indices = new HashSet<int>();
        foreach (UtopiaItemSave item in items)
        {
            if (item == null || string.IsNullOrEmpty(item.id) || item.id.Length > 120 ||
                item.index < 0 || item.index >= maxIndex || !indices.Add(item.index) ||
                (needsQuantity && item.quantity <= 0))
                return false;
        }
        return true;
    }

    private static bool RotationValid(Quaternion value)
    {
        if (!Finite(value.x) || !Finite(value.y) || !Finite(value.z) || !Finite(value.w)) return false;
        return Mathf.Abs(Quaternion.Dot(value, value) - 1f) < .02f;
    }

    private static bool Finite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
