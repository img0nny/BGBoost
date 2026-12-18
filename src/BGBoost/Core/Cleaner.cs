using System.Runtime.InteropServices;

namespace BGBoost.Core;

/// <summary>불필요한 파일 정리. 사용 중이라 지울 수 없는 파일은 건너뛴다.</summary>
public static class Cleaner
{
    public sealed record Target(string Dir, string Pattern = "*", bool Recursive = true, int MinAgeHours = 0);

    public sealed class Category
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required string Description { get; init; }
        public required string Icon { get; init; }
        public bool Default { get; init; } = true;
        public Func<IEnumerable<Target>> Targets { get; init; } = () => Array.Empty<Target>();
        public bool RecycleBin { get; init; }
    }

    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Win => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static string ProgData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    static IEnumerable<Target> ChromiumCaches(string userData)
    {
        if (!Directory.Exists(userData)) yield break;
        foreach (var profile in SafeDirs(userData))
        {
            if (!File.Exists(Path.Combine(profile, "Preferences"))) continue;
            yield return new Target(Path.Combine(profile, "Cache"));
            yield return new Target(Path.Combine(profile, "Code Cache"));
            yield return new Target(Path.Combine(profile, "GPUCache"));
        }
    }

    static IEnumerable<string> SafeDirs(string dir)
    {
        try { return Directory.GetDirectories(dir); } catch { return Array.Empty<string>(); }
    }

    public static readonly Category[] All =
    {
        new() { Id = "temp", Name = "임시 파일", Icon = "", Description = "프로그램 설치·실행 중 남은 임시 파일 (하루 지난 것만)",
            Targets = () => new[] { new Target(Path.GetTempPath(), MinAgeHours: 24), new Target(Path.Combine(Win, "Temp"), MinAgeHours: 24) } },
        new() { Id = "wu", Name = "Windows 업데이트 캐시", Icon = "", Description = "설치가 끝난 업데이트 내려받기 파일 · 배달 최적화 캐시",
            Targets = () => new[]
            {
                new Target(Path.Combine(Win, @"SoftwareDistribution\Download"), MinAgeHours: 24),
                new Target(Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")),
            } },
        new() { Id = "browser", Name = "브라우저 캐시", Icon = "", Description = "Chrome · Edge · 웨일 · Firefox 캐시 (로그인·방문 기록은 지우지 않음)",
            Targets = () => ChromiumCaches(Path.Combine(Local, @"Google\Chrome\User Data"))
                .Concat(ChromiumCaches(Path.Combine(Local, @"Microsoft\Edge\User Data")))
                .Concat(ChromiumCaches(Path.Combine(Local, @"Naver\Naver Whale\User Data")))
                .Concat(ChromiumCaches(Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data")))
                .Concat(SafeDirs(Path.Combine(Local, @"Mozilla\Firefox\Profiles")).Select(p => new Target(Path.Combine(p, "cache2")))) },
        new() { Id = "recycle", Name = "휴지통", Icon = "", Description = "모든 드라이브의 휴지통 비우기", RecycleBin = true },
        new() { Id = "logs", Name = "로그 · 오류 보고 파일", Icon = "", Description = "Windows 로그(7일 지난 것) · 프로그램 충돌 덤프 · 오류 보고서",
            Targets = () => new[]
            {
                new Target(Path.Combine(Win, "Logs"), "*.log", MinAgeHours: 24 * 7),
                new Target(Path.Combine(Win, "Logs"), "*.etl", MinAgeHours: 24 * 7),
                new Target(Path.Combine(Win, "Minidump")),
                new Target(Win, "MEMORY.DMP", Recursive: false),
                new Target(Path.Combine(Local, "CrashDumps")),
                new Target(Path.Combine(Local, @"Microsoft\Windows\WER")),
                new Target(Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportArchive")),
                new Target(Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportQueue")),
            } },
        new() { Id = "thumbs", Name = "썸네일 캐시", Icon = "", Description = "탐색기 미리보기 그림 캐시 (필요하면 다시 만들어짐)",
            Targets = () => new[] { new Target(Path.Combine(Local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db", Recursive: false) } },
        new() { Id = "shader", Name = "그래픽 셰이더 캐시", Icon = "", Description = "DirectX · NVIDIA · AMD 셰이더 캐시. 드라이버 업데이트 후 끊길 때만 권장 (지우면 첫 판 로딩이 잠깐 느려짐)",
            Default = false,
            Targets = () => new[]
            {
                new Target(Path.Combine(Local, "D3DSCache")),
                new Target(Path.Combine(Local, @"NVIDIA\DXCache")),
                new Target(Path.Combine(Local, @"NVIDIA\GLCache")),
                new Target(Path.Combine(Local, @"AMD\DxCache")),
            } },
        new() { Id = "prefetch", Name = "프리페치 파일", Icon = "", Description = "프로그램 실행 기록. 지워도 빨라지지 않고 다음 실행이 잠깐 느려지므로 공간이 꼭 필요할 때만",
            Default = false,
            Targets = () => new[] { new Target(Path.Combine(Win, "Prefetch"), "*.pf", Recursive: false) } },
    };

    static IEnumerable<FileInfo> Files(Target t)
    {
        if (!Directory.Exists(t.Dir)) yield break;
        var opt = new EnumerationOptions { RecurseSubdirectories = t.Recursive, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        IEnumerable<FileInfo> files;
        try { files = new DirectoryInfo(t.Dir).EnumerateFiles(t.Pattern, opt); } catch { yield break; }
        var cutoff = DateTime.Now.AddHours(-t.MinAgeHours);
        foreach (var f in files)
        {
            bool ok;
            try { ok = t.MinAgeHours == 0 || f.LastWriteTime < cutoff; } catch { continue; }
            if (ok) yield return f;
        }
    }

    public static long Measure(Category c)
    {
        if (c.RecycleBin) return RecycleBinSize();
        long sum = 0;
        foreach (var t in c.Targets())
            foreach (var f in Files(t)) { try { sum += f.Length; } catch { } }
        return sum;
    }

    /// <summary>정리하고 실제로 지운 바이트 수를 돌려준다.</summary>
    public static long Clean(Category c)
    {
        if (c.RecycleBin)
        {
            long before = RecycleBinSize();
            SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4); // 확인창·진행창·소리 없음
            return Math.Max(0, before - RecycleBinSize());
        }
        long freed = 0;
        foreach (var t in c.Targets())
        {
            foreach (var f in Files(t).ToList())
            {
                try
                {
                    long len = f.Length;
                    if (f.IsReadOnly) f.IsReadOnly = false;
                    f.Delete();
                    freed += len;
                }
                catch { /* 사용 중인 파일 */ }
            }
            if (t.Recursive && t.Pattern == "*") RemoveEmptyDirs(t.Dir);
        }
        Store.Log($"[파일 정리] {c.Name}: {SysInfo.Size(freed)}");
        return freed;
    }

    static void RemoveEmptyDirs(string root)
    {
        try
        {
            foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    static long RecycleBinSize()
    {
        var i = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref i) == 0 ? i.i64Size : 0;
    }

    // ── 중복 파일

    public sealed record DupGroup(long Size, List<string> Files);

    public static readonly string[] DupFolders =
    {
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
    };

    /// <summary>바탕화면·문서·다운로드·사진·동영상·음악에서 내용이 같은 1MB 이상 파일 묶음을 찾는다.</summary>
    public static List<DupGroup> FindDuplicates(IProgress<string>? progress, CancellationToken ct)
    {
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
        var bySize = new Dictionary<long, List<string>>();
        foreach (var root in DupFolders.Distinct().Where(Directory.Exists))
        {
            progress?.Report("목록 읽는 중: " + root);
            foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", opt))
            {
                ct.ThrowIfCancellationRequested();
                long len;
                try { len = f.Length; } catch { continue; }
                if (len < 1 << 20) continue;
                if (!bySize.TryGetValue(len, out var l)) bySize[len] = l = new List<string>();
                l.Add(f.FullName);
            }
        }
        var result = new List<DupGroup>();
        var candidates = bySize.Where(kv => kv.Value.Count > 1).ToList();
        int n = 0;
        foreach (var (size, files) in candidates)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"내용 비교 중 {++n}/{candidates.Count}");
            foreach (var g in files.GroupBy(f => Hash(f, 1 << 16)).Where(g => g.Key != null && g.Count() > 1))
                foreach (var g2 in g.GroupBy(f => Hash(f, long.MaxValue)).Where(x => x.Key != null && x.Count() > 1))
                    result.Add(new DupGroup(size, g2.OrderBy(File.GetCreationTime).ToList()));
        }
        return result.OrderByDescending(g => g.Size * (g.Files.Count - 1)).ToList();
    }

    static string? Hash(string path, long limit)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            using var sha = System.Security.Cryptography.SHA256.Create();
            var buf = new byte[1 << 16];
            long left = limit;
            int read;
            while (left > 0 && (read = fs.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0)
            {
                sha.TransformBlock(buf, 0, read, null, 0);
                left -= read;
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return Convert.ToHexString(sha.Hash!);
        }
        catch { return null; }
    }
}
