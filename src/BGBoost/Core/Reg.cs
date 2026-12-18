using Microsoft.Win32;

namespace BGBoost.Core;

/// <summary>레지스트리 값 하나의 스냅샷.</summary>
public sealed record RegSnapshot(bool Exists, RegistryValueKind Kind, string Data);

public static class Reg
{
    public static RegistryKey Base(RegistryHive hive) => RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);

    public static RegSnapshot Read(RegistryHive hive, string path, string name)
    {
        using var root = Base(hive);
        using var key = root.OpenSubKey(path, false);
        if (key == null) return new RegSnapshot(false, RegistryValueKind.Unknown, "");
        object? v = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (v == null) return new RegSnapshot(false, RegistryValueKind.Unknown, "");
        var kind = key.GetValueKind(name);
        return new RegSnapshot(true, kind, Encode(v, kind));
    }

    public static void Write(RegistryHive hive, string path, string name, RegistryValueKind kind, string data)
    {
        using var root = Base(hive);
        using var key = root.CreateSubKey(path, true) ?? throw new InvalidOperationException("키를 열 수 없음: " + path);
        key.SetValue(name, Decode(data, kind), kind);
    }

    public static void Delete(RegistryHive hive, string path, string name)
    {
        using var root = Base(hive);
        using var key = root.OpenSubKey(path, true);
        key?.DeleteValue(name, false);
    }

    public static void Restore(RegistryHive hive, string path, string name, RegSnapshot original)
    {
        if (original.Exists) Write(hive, path, name, original.Kind, original.Data);
        else Delete(hive, path, name);
    }

    static string Encode(object v, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.DWord => unchecked((uint)(int)v).ToString(),
        RegistryValueKind.QWord => unchecked((ulong)(long)v).ToString(),
        RegistryValueKind.Binary => Convert.ToBase64String((byte[])v),
        RegistryValueKind.MultiString => string.Join("\u0001", (string[])v),
        _ => v.ToString() ?? "",
    };

    static object Decode(string data, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.DWord => unchecked((int)uint.Parse(data)),
        RegistryValueKind.QWord => unchecked((long)ulong.Parse(data)),
        RegistryValueKind.Binary => Convert.FromBase64String(data),
        RegistryValueKind.MultiString => data.Split('\u0001'),
        _ => data,
    };

    // 백업 사전에 스냅샷 저장/복원
    public static void Put(Dictionary<string, string> b, string prefix, RegSnapshot s)
    {
        b[prefix + ".exists"] = s.Exists ? "1" : "0";
        b[prefix + ".kind"] = s.Kind.ToString();
        b[prefix + ".data"] = s.Data;
    }

    public static RegSnapshot? Get(Dictionary<string, string> b, string prefix)
    {
        if (!b.TryGetValue(prefix + ".exists", out var e)) return null;
        Enum.TryParse(b.GetValueOrDefault(prefix + ".kind", "Unknown"), out RegistryValueKind kind);
        return new RegSnapshot(e == "1", kind, b.GetValueOrDefault(prefix + ".data", ""));
    }
}
