using System.Diagnostics;
using System.Security;

namespace BGBoost.Core;

/// <summary>
/// Windows 로그인 시 자동 실행. 관리자 권한 앱이라 레지스트리 Run 키 대신 작업 스케줄러(가장 높은 권한)를 써서
/// 부팅할 때마다 UAC 창이 뜨지 않게 한다.
/// </summary>
public static class AutoStart
{
    const string TaskName = "BG Boost";

    public static bool IsEnabled()
    {
        var (code, _) = Run("/Query", "/TN", TaskName);
        return code == 0;
    }

    public static bool Enable(out string error)
    {
        string exe = Environment.ProcessPath ?? Application.ExecutablePath;
        string user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>BG Boost: 로그인하면 트레이에서 배그 최적화를 유지합니다.</Description></RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--tray</Arguments></Exec></Actions>
            </Task>
            """;
        string tmp = Path.Combine(Path.GetTempPath(), "bgboost-task.xml");
        File.WriteAllText(tmp, xml, System.Text.Encoding.Unicode);
        try
        {
            var (code, output) = Run("/Create", "/TN", TaskName, "/XML", tmp, "/F");
            error = code == 0 ? "" : output.Trim();
            Store.Log(code == 0 ? "자동 실행 등록: " + exe : "자동 실행 등록 실패: " + output);
            return code == 0;
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    public static void Disable()
    {
        var (code, output) = Run("/Delete", "/TN", TaskName, "/F");
        Store.Log(code == 0 ? "자동 실행 해제" : "자동 실행 해제 실패: " + output);
    }

    /// <summary>exe를 옮긴 경우 등록된 경로를 현재 위치로 갱신.</summary>
    public static void RefreshPathIfMoved()
    {
        var (code, output) = Run("/Query", "/TN", TaskName, "/XML");
        if (code != 0) return;
        string exe = Environment.ProcessPath ?? "";
        if (exe.Length > 0 && !output.Contains(SecurityElement.Escape(exe), StringComparison.OrdinalIgnoreCase)) Enable(out _);
    }

    static (int, string) Run(params string[] args)
    {
        var psi = new ProcessStartInfo("schtasks.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return (p.ExitCode, o);
    }
}
