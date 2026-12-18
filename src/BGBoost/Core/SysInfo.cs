using System.Text.Json;

namespace BGBoost.Core;

/// <summary>대시보드용 PC 정보와 보안 상태 (읽기 전용).</summary>
public sealed class SysInfo
{
    public string Cpu { get; set; } = "";
    public string Gpu { get; set; } = "";
    public double RamGB { get; set; }
    public string Board { get; set; } = "";
    public string Os { get; set; } = "";
    public string Disk { get; set; } = "";
    public string AvName { get; set; } = "";
    public bool AvOn { get; set; }
    public bool AvKnown { get; set; }

    public static SysInfo Read()
    {
        const string script = """
            $cpu = [string](Get-CimInstance Win32_Processor | Select-Object -First 1).Name
            $gpu = (@(Get-CimInstance Win32_VideoController | Where-Object { $_.Name -notmatch 'Basic|Remote|Virtual|Parsec|Meta' } | ForEach-Object { $_.Name }) -join ' / ')
            $ram = [math]::Round(((Get-CimInstance Win32_PhysicalMemory | Measure-Object Capacity -Sum).Sum / 1GB), 0)
            $bb = Get-CimInstance Win32_BaseBoard | Select-Object -First 1
            $os = Get-CimInstance Win32_OperatingSystem
            $disks = @(Get-PhysicalDisk -ErrorAction SilentlyContinue | ForEach-Object { '{0} ({1:N0} GB)' -f $_.FriendlyName, ($_.Size / 1GB) }) -join ' / '
            $avName = ''; $avOn = $false; $known = $false
            try {
              $mp = Get-MpComputerStatus -ErrorAction Stop
              if ($mp.AMServiceEnabled -and $mp.AntivirusEnabled) { $avName = 'Microsoft Defender'; $avOn = [bool]$mp.RealTimeProtectionEnabled; $known = $true }
            } catch { }
            if (-not $avOn) {
              $av = @(Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction SilentlyContinue)
              foreach ($a in $av) {
                $on = ((([int]$a.productState) -shr 12) -band 0xF) -eq 1
                if ($on) { $avName = [string]$a.displayName; $avOn = $true; $known = $true; break }
                elseif (-not $known) { $avName = [string]$a.displayName; $known = $true }
              }
            }
            [pscustomobject]@{
              Cpu = $cpu.Trim(); Gpu = $gpu; RamGB = $ram
              Board = ('{0} {1}' -f $bb.Manufacturer, $bb.Product).Trim()
              Os = ('{0} ({1})' -f $os.Caption.Replace('Microsoft ', ''), $os.BuildNumber)
              Disk = $disks; AvName = $avName; AvOn = $avOn; AvKnown = $known
            } | ConvertTo-Json -Compress
            """;
        var r = Ps.Run(script, 60000);
        try { return JsonSerializer.Deserialize<SysInfo>(r.Output.Split('\n').Last(l => l.TrimStart().StartsWith("{"))) ?? new SysInfo(); }
        catch { return new SysInfo(); }
    }

    public static (long Total, long Free) SystemDrive()
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            return (d.TotalSize, d.AvailableFreeSpace);
        }
        catch { return (0, 0); }
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        >= 1L << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} B",
    };
}
