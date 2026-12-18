using System.Runtime.InteropServices;

namespace BGBoost.Core;

/// <summary>NVIDIA 드라이버 프로필(DRS) 최소 래퍼. 배그(TslGame.exe) 프로필의 DWORD 설정만 읽고 쓴다.</summary>
public sealed class NvApi : IDisposable
{
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitDelegate();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int CreateSessionDelegate(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SessionDelegate(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int FindAppDelegate(IntPtr session, [MarshalAs(UnmanagedType.LPArray)] ushort[] appName, out IntPtr profile, IntPtr application);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetSettingDelegate(IntPtr session, IntPtr profile, uint settingId, IntPtr setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetSettingDelegate(IntPtr session, IntPtr profile, IntPtr setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DeleteSettingDelegate(IntPtr session, IntPtr profile, uint settingId);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumSettingsDelegate(IntPtr session, IntPtr profile, uint startIndex, ref uint count, IntPtr settings);

    public sealed record SettingInfo(uint Id, string Name, uint Type, uint Location, bool IsPredefined, uint PredefinedValue, uint Value);

    /// <summary>프로필에 들어 있는 모든 설정. IsPredefined=false 이면 사용자가 NVIDIA 제어판에서 바꾼 값.</summary>
    public List<SettingInfo> EnumSettings(IntPtr profile)
    {
        var fn = Fn<EnumSettingsDelegate>(0xAE3039DA);
        var list = new List<SettingInfo>();
        const uint batch = 32;
        IntPtr buf = Marshal.AllocHGlobal(SettingSize * (int)batch);
        try
        {
            for (uint start = 0; ; start += batch)
            {
                Zero(buf, SettingSize * (int)batch);
                for (int i = 0; i < batch; i++) Marshal.WriteInt32(buf, i * SettingSize, (int)SettingVer1);
                uint count = batch;
                int r = fn(_session, profile, start, ref count, buf);
                if (r == -7 /* END_ENUMERATION */ || count == 0) break;
                if (r != NVAPI_OK) throw new InvalidOperationException("설정 목록 읽기 실패: " + r);
                for (int i = 0; i < count; i++)
                {
                    IntPtr s = buf + i * SettingSize;
                    string name = Marshal.PtrToStringUni(s + OffName) ?? "";
                    list.Add(new SettingInfo(
                        (uint)Marshal.ReadInt32(s, OffId), name,
                        (uint)Marshal.ReadInt32(s, OffType), (uint)Marshal.ReadInt32(s, OffLocation),
                        Marshal.ReadInt32(s, OffIsCurrentPredefined) != 0,
                        (uint)Marshal.ReadInt32(s, OffPredefined), (uint)Marshal.ReadInt32(s, OffCurrent)));
                }
                if (count < batch) break;
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    static T Fn<T>(uint id) where T : Delegate
    {
        IntPtr p = QueryInterface(id);
        if (p == IntPtr.Zero) throw new InvalidOperationException($"NvAPI 함수 0x{id:X8} 없음");
        return Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    // NVDRS_SETTING_V1 레이아웃
    const int SettingSize = 12320;
    const int OffName = 4, OffId = 4100, OffType = 4104, OffLocation = 4108, OffIsCurrentPredefined = 4112, OffPredefinedValid = 4116, OffPredefined = 4120, OffCurrent = 8220;
    const uint SettingVer1 = SettingSize | (1u << 16);
    public const int NVAPI_OK = 0, NVAPI_SETTING_NOT_FOUND = -160, NVAPI_EXECUTABLE_NOT_FOUND = -166;

    readonly IntPtr _session;
    readonly SessionDelegate _save, _destroy;
    readonly GetSettingDelegate _get;
    readonly SetSettingDelegate _set;
    readonly DeleteSettingDelegate _delete;
    readonly FindAppDelegate _findApp;

    public static bool Available
    {
        get
        {
            try { return NativeLibrary.TryLoad("nvapi64.dll", out _) && Fn<InitDelegate>(0x0150E828)() == NVAPI_OK; }
            catch { return false; }
        }
    }

    public NvApi()
    {
        int r = Fn<InitDelegate>(0x0150E828)();
        if (r != NVAPI_OK) throw new InvalidOperationException("NvAPI 초기화 실패: " + r);
        r = Fn<CreateSessionDelegate>(0x0694D52E)(out _session);
        if (r != NVAPI_OK) throw new InvalidOperationException("드라이버 프로필 세션 실패: " + r);
        r = Fn<SessionDelegate>(0x375DBD6B)(_session); // LoadSettings
        if (r != NVAPI_OK) throw new InvalidOperationException("드라이버 프로필 읽기 실패: " + r);
        _save = Fn<SessionDelegate>(0xFCBC7E14);
        _destroy = Fn<SessionDelegate>(0xDAD9CFF8);
        _get = Fn<GetSettingDelegate>(0x73BF8338);
        _set = Fn<SetSettingDelegate>(0x577DD202);
        _delete = Fn<DeleteSettingDelegate>(0xE4A26362);
        _findApp = Fn<FindAppDelegate>(0xEEE566B2);
    }

    static void Zero(IntPtr p, int size) => Marshal.Copy(new byte[size], 0, p, size);

    static ushort[] Unicode(string s)
    {
        var a = new ushort[2048];
        for (int i = 0; i < s.Length && i < 2047; i++) a[i] = s[i];
        return a;
    }

    /// <summary>실행 파일 이름으로 프로필 찾기 (드라이버에 기본 등록된 배그 프로필).</summary>
    public IntPtr FindProfileForExe(string exeName)
    {
        // NVDRS_APPLICATION 버전 V4 → V3 → V2 순서로 시도
        int[] sizes = { 20492, 16396, 16392 };
        uint[] vers = { 4, 3, 2 };
        for (int i = 0; i < sizes.Length; i++)
        {
            IntPtr app = Marshal.AllocHGlobal(sizes[i]);
            try
            {
                Zero(app, sizes[i]);
                Marshal.WriteInt32(app, 0, (int)((uint)sizes[i] | (vers[i] << 16)));
                int r = _findApp(_session, Unicode(exeName), out IntPtr profile, app);
                if (r == NVAPI_OK) return profile;
                if (r == NVAPI_EXECUTABLE_NOT_FOUND) return IntPtr.Zero;
            }
            finally { Marshal.FreeHGlobal(app); }
        }
        return IntPtr.Zero;
    }

    /// <summary>프로필에 사용자가 직접 지정한 값(없으면 null)과 실제 적용 값.</summary>
    public (uint? UserValue, uint? Effective) GetDword(IntPtr profile, uint settingId)
    {
        IntPtr s = Marshal.AllocHGlobal(SettingSize);
        try
        {
            Zero(s, SettingSize);
            Marshal.WriteInt32(s, 0, (int)SettingVer1);
            int r = _get(_session, profile, settingId, s);
            if (r == NVAPI_SETTING_NOT_FOUND) return (null, null);
            if (r != NVAPI_OK) throw new InvalidOperationException($"설정 0x{settingId:X8} 읽기 실패: {r}");
            uint cur = (uint)Marshal.ReadInt32(s, OffCurrent);
            uint location = (uint)Marshal.ReadInt32(s, OffLocation);
            // location 0 = 현재 프로필에 직접 저장된 값
            return (location == 0 ? cur : null, cur);
        }
        finally { Marshal.FreeHGlobal(s); }
    }

    public void SetDword(IntPtr profile, uint settingId, uint value)
    {
        IntPtr s = Marshal.AllocHGlobal(SettingSize);
        try
        {
            Zero(s, SettingSize);
            Marshal.WriteInt32(s, 0, (int)SettingVer1);
            Marshal.WriteInt32(s, OffId, (int)settingId);
            Marshal.WriteInt32(s, OffType, 0); // NVDRS_DWORD_TYPE
            Marshal.WriteInt32(s, OffCurrent, (int)value);
            int r = _set(_session, profile, s);
            if (r != NVAPI_OK) throw new InvalidOperationException($"설정 0x{settingId:X8} 쓰기 실패: {r}");
        }
        finally { Marshal.FreeHGlobal(s); }
    }

    public void DeleteSetting(IntPtr profile, uint settingId)
    {
        int r = _delete(_session, profile, settingId);
        if (r != NVAPI_OK && r != NVAPI_SETTING_NOT_FOUND) throw new InvalidOperationException($"설정 0x{settingId:X8} 삭제 실패: {r}");
    }

    public void Save()
    {
        int r = _save(_session);
        if (r != NVAPI_OK) throw new InvalidOperationException("드라이버 프로필 저장 실패: " + r);
    }

    public void Dispose() { try { _destroy(_session); } catch { } }
}
