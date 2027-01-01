# Windows 구현

## 동작

```text
Codex notify / lifecycle hook ─┐
Claude Code hook ──────────────┤
Grok hook ─────────────────────┤
Gemini CLI hook ───────────────┼→ Windows helper (send)
Copilot CLI hook ──────────────┤
사용자 차단 훅 ────────────────┘    → 부모 프로세스에서 VSCode 셸 PID 탐색
                                  → 창별 named pipe (무작위 인증 토큰)
                                  → VSCode 확장이 해당 터미널 확인
                                  → Windows toast + SFX + 작업표시줄 점멸

알림 클릭 → Windows URL protocol → helper (focus)
         → 원래 창의 확장 → Terminal.show(false)
         → 원래 Windows 창 복원 및 활성화
```

등록된 VSCode 터미널이 없으면 훅의 부모 프로세스 중 **창을 가진 가장 가까운 프로세스**를 확인합니다.

| 실행 위치 | 알림 | 클릭 |
| --- | --- | --- |
| VSCode 통합 터미널 | 토스트·SFX·점멸 | 원래 창과 터미널 |
| Claude 앱(Code), Codex(ChatGPT) 앱 | 토스트·SFX·점멸 | 앱 창 (특정 대화는 선택하지 않음) |
| 그 외 터미널·앱 | 토스트·SFX | 이동 없음 |

프로젝트명/탭 순번으로 찾지 않습니다. VSCode가 제공한 **셸 PID → 터미널 객체**를 창별로 등록합니다. 알림의 프로젝트명은 훅 payload의 `cwd`에서 얻습니다. 따라서 같은 프로젝트·같은 에이전트를 여러 터미널에서 실행해도 구분합니다. 확장 설치 후 기존 일반 터미널도 등록되므로 실행 명령을 바꿀 필요가 없습니다.

## 준비

- Windows 10 **2004 / build 19041 이상**, 또는 Windows 11.
- VSCode 터미널로 이동하려면 로컬 VSCode Stable 1.95 이상 (`code.cmd`가 PATH에 있어야 함). 없으면 확장을 건너뛰고 데스크톱 앱 알림만 설치합니다.
- Node.js **22 이상**, npm, **.NET SDK 8 이상**, git. `apply.bat`는 저장소 기본 브랜치를 받아 빌드하므로 이 도구와 인터넷이 필요합니다.
- Windows PowerShell 5.1 또는 PowerShell 7.
- Codex CLI **0.157.1**, Claude Code **2.1.283**, Grok **1.0.44**, Gemini CLI **0.49.0**, GitHub Copilot CLI **1.0.44** 설정 스키마를 기준으로 작성. 오래된 버전은 먼저 업데이트하세요. 설치 스크립트는 PATH에서 `codex`, `claude`, `grok`, `gemini`, `copilot`을 찾고, 있는 CLI만 연결합니다. Claude·Codex는 Microsoft Store/MSIX 데스크톱 앱만 설치되어 있어도 연결합니다.

빌드된 helper는 self-contained이므로 **실행용 .NET 런타임은 별도 설치하지 않아도 됩니다**. 관리자 실행은 필요하지 않습니다. VSCode와 에이전트는 일반 사용자 권한으로 실행하세요.

## 빌드 → 검증 → 설치

**`Windows/apply.bat`를 더블클릭하면 저장소 기본 브랜치를 받아 설치·업데이트합니다.** 어느 디렉터리에서 실행해도 BAT 파일 위치를 기준으로 파이프라인을 찾으며, 완료/실패 후 창이 유지됩니다. 관리자 권한은 필요하지 않습니다.

`Windows/release.json`의 `repository` → 기존 설치 기록 → GitHub `origin` 순으로 저장소를 찾습니다. 받은 커밋이 설치된 `sourceCommit`, 아키텍처, 저장소와 같으면 다시 빌드하지 않습니다. 체크아웃은 `%LOCALAPPDATA%\AgentTerminalNotifier\source`에 두며, 지금 작업 중인 트리의 변경은 포함하지 않습니다. 이 체크아웃을 빌드하려면 `apply.bat -Local`을 사용하세요. 저장소가 없으면 로컬 빌드·검증·설치로 동작합니다. fetch에 실패하면 기존 설치는 그대로 둡니다. 비공개 저장소는 git에 설정된 자격 증명을 사용합니다.

CPU 아키텍처는 자동 감지합니다. 명시하려면 `Windows\apply.bat -Runtime win-arm64`를 사용하세요.

업데이트 규칙:

- 기본 브랜치의 최신 커밋을 가져옵니다. 설치된 커밋·아키텍처·저장소가 같으면 재설치하지 않습니다.
- 커밋이 달라지면 그 소스를 빌드해 설치합니다. 같은 패키지 버전의 새 커밋도 다시 설치합니다. 더 낮은 버전은 거부합니다.
- fetch·clone에 실패하면 기존 설치에 손대지 않습니다. 설치 단계 실패 시 백업으로 helper·SFX·설정·확장을 복구하며, 복구 실패 시 수동 복구용 백업 경로를 출력합니다.
- 성공할 때만 `installed.json`을 갱신하고 업데이터도 교체합니다. 다음 실행은 설치된 최신 업데이터를 사용하므로 이전 체크아웃의 BAT도 계속 사용할 수 있습니다.

저장소 루트에서:

```powershell
# 1. 빌드 + 단위 검증 + 실제 Windows IPC 검증 + VSIX 패키징
powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\scripts\pipeline.ps1

# 2. 검증을 다시 실행한 후 사용자 전역 설치
powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\scripts\pipeline.ps1 -Install

# 또는 1번에서 만든 결과만 설치
powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\scripts\install.ps1
```

ARM64 Windows에서는 `pipeline.ps1 -Runtime win-arm64 -Install`을 사용하세요.

산출물은 `Windows/dist/bin/`과 `Windows/dist/agent-terminal-notifier.vsix`입니다. 기본 파이프라인은 사용자 설정·레지스트리·VSCode 설치 상태를 변경하지 않고, 실제 알림도 띄우지 않습니다. IPC 테스트는 임시 디렉터리에 별도 등록을 만들어 검증 후 제거합니다.

설치가 변경하는 범위:

| 위치 | 변경 |
|---|---|
| `%LOCALAPPDATA%/AgentTerminalNotifier/bin/` | helper와 실행 의존성 복사 |
| `%LOCALAPPDATA%/AgentTerminalNotifier/sounds/` | ElevenLabs WAV 4개 설치; 이전 기본 톤은 백업 후 교체, 사용자 WAV는 보존 |
| `%LOCALAPPDATA%/AgentTerminalNotifier/backups/` | 설정 원본 + 복구 manifest |
| `%LOCALAPPDATA%/AgentTerminalNotifier/installed.json` | 설치 버전·아키텍처·커밋·저장소 기록 |
| `%LOCALAPPDATA%/AgentTerminalNotifier/updater/` | 다음 실행에서 사용하는 최신 업데이터 |
| `%LOCALAPPDATA%/AgentTerminalNotifier/source/` | 업데이트용 저장소 체크아웃 |
| 사용자 VSCode 확장 | `local-tools.agent-terminal-notifier` 설치 |
| `HKCU/Software/Classes/agent-terminal-notifier` | 알림 클릭용 URL protocol |
| Windows 알림 앱 등록 | Microsoft notifications toolkit의 사용자 앱 등록 |
| `~/.codex/config.toml` | 완료용 `notify`, 필요 시 `features.hooks = true` |
| `~/.codex/hooks.json` | 승인 요청·사용자 중단 훅 추가 |
| `~/.claude/settings.json` | 응답 종료·알림·API 오류 훅 추가 |
| `~/.grok/hooks/agent-terminal-notifier.json` | 응답 종료·승인 대기·사용자 중단·API 오류 훅. `GROK_HOME`이 있으면 그 경로 |
| `~/.gemini/settings.json` | 응답 종료·도구 권한 알림 훅. `GEMINI_CLI_HOME`이 있으면 그 경로 |
| `~/.copilot/hooks/agent-terminal-notifier.json` | 응답 종료·권한/입력 대기·오류 훅. `COPILOT_HOME`이 있으면 그 경로 |

`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `GROK_HOME`, `GEMINI_CLI_HOME`, `COPILOT_HOME` 환경 변수가 있으면 그 경로를 사용합니다. 기존 모델·권한·MCP·사용자 훅은 보존합니다. TOML은 주석을 보존하며 필요한 줄만 수정하고, JSON은 의미를 보존하여 재포맷합니다. 기존 `notify`가 있으면 원래 명령/인자를 보관한 `fanout`으로 기존 명령과 새 알림을 함께 실행합니다. 제거 시 원래 명령을 복원합니다. Codex 앱이 이 도구의 `notify`를 `--previous-notify`로 감싼 경우 앱의 명령은 유지하고 안쪽 연결만 갱신·제거합니다. 기존 notify도 별도 소리를 재생한다면 두 소리가 들릴 수 있습니다. 명시적으로 꺼둔 Codex 훅이나 지원하지 않는 설정 형식은 **설정 변경 전 preflight에서 중단**합니다. 반복 설치로 훅이 중복되지 않습니다.

설치 후 **모든 VSCode 창을 Reload Window**하고 각 에이전트 세션을 다시 시작하세요. Codex가 신규 훅 신뢰 검토를 표시하면 내용을 확인하고 허용해야 실행됩니다. 설치 스크립트는 신뢰 검토를 우회하지 않습니다. CLI도 데스크톱 앱도 없는 에이전트의 설정은 만들지 않습니다. 제거는 만들어 둔 연결을 CLI가 없어도 지웁니다.

## GitHub 릴리즈 제작

제품 버전의 기준은 `Windows/extension/package.json`입니다. 다음 릴리즈에서는 `npm.cmd --prefix Windows/extension version 1.2.1 --no-git-tag-version`처럼 버전을 올리고, 코드와 lockfile을 함께 커밋하세요. 같은 버전의 asset을 교체하지 마세요.

저장소 루트에서 다음 명령으로 빌드·검증·배포용 ZIP을 생성합니다. **사용자 설정 설치와 GitHub 업로드는 수행하지 않습니다.**

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\release.ps1
# ARM64 패키지는 ARM64 Windows에서 생성·검증
# powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\release.ps1 -Runtime win-arm64
```

`Windows/dist/releases/v1.2.0/`에 ZIP과 `.sha256`이 생성됩니다. ZIP에는 빌드된 helper·VSIX·기본 SFX·설정 도구·업데이터·파일 해시 manifest가 포함됩니다. 소스 변경사항을 먼저 커밋해야 패키지의 `sourceCommit`이 실제 릴리즈 커밋을 가리킵니다.

`apply.bat`는 이 ZIP을 받지 않습니다. 코드를 push한 뒤 BAT를 실행하면 기본 브랜치를 받아 빌드합니다. 같은 커밋이면 노란색 `Nothing changed`와 함께 Codex, Claude Code, Grok, Gemini CLI, Copilot CLI 상태가 출력됩니다. 실제로 설치되면 바뀐 항목은 녹색입니다. ZIP은 파일을 직접 나눠야 할 때만 GitHub Release에 올리면 됩니다. 올릴 때는 패키지와 같은 `v1.2.0` 태그의 정식 릴리즈에 다음 파일을 첨부하세요.

- `agent-terminal-notifier-windows-win-x64.zip`
- `agent-terminal-notifier-windows-win-x64.zip.sha256`

ARM64 패키지도 같은 릴리즈에 대응 `.sha256`과 함께 첨부할 수 있습니다. `release.ps1`은 ZIP digest와 내부 파일 해시를 검사합니다. 같은 버전의 ZIP을 교체하지 말고 버전을 올리세요.

## 직접 테스트: 먼저 가짜 이벤트, 다음 실제 에이전트

1. VSCode 창 두 개(A/B)를 열고, 각 창에서 터미널을 두 개 이상 엽니다. 동일 프로젝트 창/터미널도 테스트하세요.
2. 각 창에 한 번 포커스를 주고, 명령 팔레트에서 **Agent Notifier: Show Registered Terminals** 실행. 셸 PID와 `window captured: true` 확인.
3. A의 첫 터미널을 선택하고 **Agent Notifier: Test Active Terminal** 실행. 완료 SFX와 프로젝트명이 있는 알림 확인.
4. B의 다른 터미널로 이동한 뒤 알림 클릭. **A 창 + A의 원래 터미널 + 입력 커서**로 돌아오는지 확인.
5. A 터미널에서 아래 명령으로 5초 뒤 알림을 예약하고, B 창 또는 다른 앱으로 이동. 알림·SFX·A 창 작업표시줄 점멸 확인.

```powershell
$notifier = Join-Path $env:LOCALAPPDATA 'AgentTerminalNotifier/bin/AgentTerminalNotifier.exe'
Start-Sleep -Seconds 5
'{}' | & $notifier send test attention --strict | Out-Host
```

6. 두 창의 각 터미널에서 반복. 알림 클릭이 같은 프로젝트의 다른 터미널로 가지 않아야 합니다.
7. 알림이 남은 상태에서 해당 터미널을 닫고 클릭. 세션 종료 안내가 나와야 하고 다른 터미널로 이동하면 안 됩니다.
8. 알림을 발생시킨 다음 VSCode를 Reload Window하고 **오래된 알림** 클릭. 오래된 연결은 종료 안내가 나와야 합니다. 새 알림은 복원된 터미널로 정상 이동해야 합니다.
9. 실제 `codex`에 짧은 요청 → 응답 종료 시 알림. 승인 모드에서 승인이 필요한 명령 → 승인 대기 알림. 진행 중 Esc/Ctrl+C 중단 → 중단 알림.
10. 실제 `claude`에 짧은 요청 → 응답 종료 알림. 승인 요청을 약 6초 이상 대기 → 입력 대기 알림. API 오류 발생 시 오류 알림.
11. 실제 `grok`에 짧은 요청 → 응답 종료 알림. 권한 프롬프트 → 입력 대기 알림. Ctrl+C 중단 → 중단 알림. API 오류 → 오류 알림. 세션을 그냥 종료하면 완료 알림이 나오면 안 됩니다.
12. 실제 `gemini`에 짧은 요청 → 응답 종료 알림. 도구 권한 프롬프트 → 입력 대기 알림.
13. 실제 `copilot`에 짧은 요청 → 응답 종료 알림. 권한 또는 추가 입력 프롬프트 → 입력 대기 알림. 실행 오류 → 오류 알림.
14. Claude 앱의 Code 세션과 Codex 앱에 짧은 요청을 보내고 다른 창으로 이동 → 응답 종료 알림. 클릭 시 해당 앱 창이 앞으로 와야 합니다. Codex 앱은 승인 요청 알림도 확인하세요.

Windows 알림 센터에 남은 알림도 클릭할 수 있습니다. 터미널별 마지막 알림으로 교체되며 8시간 후 만료합니다.

## 기존 차단 훅 연결

`PermissionRequest`는 승인 대기이며, **다른 훅이 차단했다는 이벤트와 같지 않습니다**. 다른 훅의 임의 차단을 전역으로 추측하지 않습니다. 실제 거절/차단 분기에 아래 호출을 삽입하세요. 원래 판단 JSON/exit code는 그대로 유지합니다.

```powershell
$notifier = Join-Path $env:LOCALAPPDATA 'AgentTerminalNotifier/bin/AgentTerminalNotifier.exe'
'{}' | & $notifier send hook blocked | Out-Null
# 원래 거절 응답/exit code를 이어서 반환
```

[예제](examples/blocked-hook.ps1)를 참조하세요. 호출은 JSON stdout을 만들지 않고, 알림 전송 실패도 기본 exit 0이므로 훅의 판단을 변경하지 않습니다. 진단할 때만 `--strict`로 실패를 exit 1로 바꾸세요.

## SFX와 설정

기본 파일은 `completed.wav`, `attention.wav`, `blocked.wav`, `error.wav`입니다. 설치 디렉터리의 WAV를 직접 교체하거나 VSCode 설정에서 별도 폴더를 지정하세요. PCM WAV를 사용하면 됩니다.

```json
{
  "agentNotifier.sound": true,
  "agentNotifier.flash": true,
  "agentNotifier.soundDirectory": "C:\\MySounds\\Agents"
}
```

기본 소리는 ElevenLabs로 생성한 SFX 4종입니다. 무음 제거·주파수 정리·압축·음량 정규화·짧은 페이드를 적용하고, 재생용 44.1kHz/mono/16-bit PCM WAV로 배포합니다. 평균 음량은 약 -16~-17.2dBFS이며 피크 여유를 유지합니다. WAV가 없거나 유효하지 않으면 시스템 소리로 대체합니다. 작업표시줄은 해당 창이 비활성일 때 5회 점멸합니다. 같은 세션·이벤트는 10초 동안 중복을 억제하고, Codex는 턴 ID로도 구분합니다.

`assets/sfx/manifest.json`에 생성 프롬프트·원본 경로·최적화 필터·음량 측정·SHA-256을 기록했습니다. 원본 MP3와 최적화 WAV를 Git에 포함하므로 일반 설치는 ElevenLabs API나 FFmpeg를 호출하지 않습니다. 제작자가 원본에서 다시 최적화할 때만 FFmpeg 설치 후 `node Windows/scripts/optimize-sfx.cjs`를 실행합니다.

설치는 이전 기본 톤의 해시와 `.defaults.json`의 관리 해시를 확인해 기본 파일만 갱신합니다. 교체 전 WAV는 `sounds/backups/`에 남기며 사용자 WAV와 별도 `agentNotifier.soundDirectory` 설정은 유지합니다. 이후 알림부터 새 소리를 읽으므로 SFX만 갱신할 때 VSCode 재로드는 필요하지 않습니다.

## 진단과 제한

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\scripts\doctor.ps1
```

- VSCode Output → **Agent Terminal Notifier**: 프로젝트·이벤트·터미널 이름, helper 실패 확인.
- `%LOCALAPPDATA%/AgentTerminalNotifier/errors.log`: 실행 모드와 예외 종류만 기록. 프롬프트/응답/훅 payload/클릭 토큰은 기록하지 않습니다.
- 알림이 안 뜨면 Windows 설정 → 시스템 → 알림, 방해 금지, 앱 알림 허용을 확인하세요. SFX는 별도 재생이므로 방해 금지와 무관하게 들릴 수 있습니다.
- 창 핸들은 해당 VSCode 창에 포커스가 왔을 때 캡처합니다. 설치 후 각 창에 한 번 포커스를 주세요. 핸들을 찾지 못하면 클릭 이동이 실패하며 진단 안내가 나옵니다.
- Windows가 전경 활성화를 거절하는 경우가 있어 실제 클릭 검증이 필요합니다. 우회용 키 입력/마우스 자동화는 사용하지 않습니다.
- **WSL·SSH·Dev Containers·VSCode 웹은 이번 범위 밖**이며, 외부 터미널은 클릭 이동 없이 알림만 표시합니다. 윈도우 네이티브 셸의 프로세스 계보를 사용합니다. 에이전트를 분리된 서비스/백그라운드 작업으로 실행하여 셸 부모 계보가 끊기면 연결되지 않습니다.
- VSCode 재로드 후 새 등록을 사용합니다. 재로드/종료 이전의 알림은 새 터미널에 재연결하지 않습니다.
- “완료”는 응답 종료 신호입니다. 작업 성공이나 테스트 통과를 의미하지 않습니다. Claude `Stop`과 Grok `Stop`은 다른 Stop 훅이 계속 작업하도록 차단하기 전에도 실행될 수 있습니다. 그런 검증 훅이 있다면 기본 Stop 알림을 제거하고, 해당 검증 훅의 최종 완료 분기에 `send claude completed` 또는 `send grok completed`를 통합하세요.
- Claude 사용자 Ctrl+C는 `Stop`을 발생시키지 않으므로 자동 중단 알림을 보장하지 않습니다. Codex는 `Interrupt`(이미 완료된 턴이나 세션 기록이 없는 임시 스레드에 대한 호출은 무시), Grok는 `StopCancelled`의 `user_interrupt`를 사용합니다. Gemini CLI와 Copilot CLI는 사용자 중단에 대응하는 훅이 없습니다. 임의 훅 차단은 위의 명시적 연결이 필요합니다.
- Gemini CLI는 응답 종료와 도구 권한 알림만 제공합니다. API 오류를 구분하는 훅이 없습니다. Grok 하위 에이전트 종료와 세션 종료(`channel_closed`, `shutdown`)는 알리지 않습니다.
- 데스크톱 앱 창을 닫아 트레이로 숨기면 창을 찾지 못합니다. 그 상태에서 발생한 알림은 클릭 이동이 없습니다. 앱 자체 알림도 켜져 있으면 두 알림이 함께 나올 수 있습니다.
- 훅을 실행하지 않는 앱의 일반 채팅은 알리지 않습니다.
- Antigravity는 별도 훅 파일을 사용하며 아직 연결하지 않습니다.
- 확장은 토큰을 가진 로컬 named-pipe 요청만 받고, 클릭 데이터는 터미널 선택만 허용합니다. 임의 셸 명령 실행 API는 없습니다. 로컬 등록 파일은 현재 사용자 디렉터리에 저장되며, 프로세스 충돌로 남은 등록은 실제 연결 실패 시 건너뜁니다.

## 제거 / 원본 복구

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Windows\scripts\uninstall.ps1
```

이 도구가 추가한 훅·TOML 줄·protocol·VSCode 확장만 제거합니다. 그 후 VSCode 창과 에이전트를 재시작하세요. 백업/WAV/설치 파일은 복구를 위해 남깁니다. 기존 사용자 설정을 통째로 덮어쓰지 않으므로 설치 이후 변경도 유지합니다. 전체 원본이 필요하면 `backups/<timestamp>/manifest.json`의 `file`↔`backup` 대응에 따라 복원하세요.

## GitHub 업로드

루트 저장소는 `git init -b main`으로 생성했습니다. `.gitignore`는 빌드 산출물·의존성·로그를 제외합니다. 소스와 npm/NuGet lockfile을 업로드하세요.

```powershell
git remote add origin https://github.com/<account>/agent-terminal-notifier.git
git push -u origin main
```

CI에서도 Windows runner에 Node 22, .NET SDK 8 이상을 준비하고 `Windows/scripts/pipeline.ps1`을 호출하면 됩니다. 이 저장소는 OS별 소스를 나누기 위해 **Windows 디렉터리만** 제공합니다.

## 참고

- [VSCode Terminal / window API](https://code.visualstudio.com/api/references/vscode-api)
- [Codex notify](https://learn.chatgpt.com/docs/config-file/config-advanced#notifications), [Codex lifecycle hooks](https://learn.chatgpt.com/docs/hooks)
- [Claude Code hooks](https://code.claude.com/docs/en/hooks)
- Grok hooks: CLI와 함께 설치되는 `~/.grok/docs/user-guide/10-hooks.md`
- [Gemini CLI hooks](https://geminicli.com/docs/hooks/reference)
- [GitHub Copilot CLI hooks](https://docs.github.com/en/copilot/how-tos/copilot-cli/use-hooks)
- [Windows notification activation](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-quickstart)
- [Microsoft notifications toolkit](https://www.nuget.org/packages/Microsoft.Toolkit.Uwp.Notifications/7.1.3)
