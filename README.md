# BG Boost

배틀그라운드용 Windows 최적화 도구 (WinForms, .NET 10).

- 최적화: 항목별 켜기/끄기, 바꾼 값은 모두 기록해 언제든 원래대로 되돌림
- 파일 정리 · 중복 파일 검사 · 시작 프로그램 관리 · 시스템 검사(sfc · DISM · chkdsk)
- 자동 업데이트: GitHub 릴리스의 `latest.json`을 확인하고 SHA-256이 맞을 때만 교체

## 설치
[Releases](../../releases/latest)에서 `BGBoost.exe`를 받아 실행합니다 (관리자 권한 필요).
이후 새 버전은 자동으로 설치됩니다.

## 배포 (관리자용)
1. `src/BGBoost/BGBoost.csproj`의 `<Version>`을 올린다.
2. `powershell -ExecutionPolicy Bypass -File .\release.ps1 -Notes "바뀐 점"`
