using System.Diagnostics;
using System.Text;

namespace BGBoost.Core;

/// <summary>Windows PowerShell 스크립트를 실행하고 출력(UTF-8)을 받는다.</summary>
public static class Ps
{
    public sealed record PsResult(bool Ok, string Output, string Error);

    public static PsResult Run(string script, int timeoutMs = 60000)
    {
        string full = "[Console]::OutputEncoding=[Text.Encoding]::UTF8\n$ProgressPreference='SilentlyContinue'\n" + script;
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            return new PsResult(false, "", "시간 초과");
        }
        p.WaitForExit();
        string err = stderr.Result.Trim();
        return new PsResult(p.ExitCode == 0, stdout.Result.Trim(), err);
    }

    /// <summary>PowerShell 작은따옴표 문자열 리터럴.</summary>
    public static string Q(string s) => "'" + s.Replace("'", "''") + "'";
}
