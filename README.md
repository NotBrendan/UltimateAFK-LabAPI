# UltimateAFK-LabAPI

Modern SCP: Secret Laboratory **LabAPI 1.1.7** rewrite of Ultimate-AFK in C# (.NET Framework 4.8 / `csc.exe`).

## Features
- **Full Activity Tracking**: Monitors position, look/camera rotation, voice chat, weapon shots/reloads/ADS, item usage/pickups/throws/inspects, ammo/armor pickups, flashlights, radio, coins, doors, elevators, lockers, generators, warhead lever, intercom, and **SCP-079** camera switches, door locks, blackouts, lockdowns, pings, Tesla usage, and XP gain.
- **HintServiceMeow Coexistence & Grace Countdown**: Auto-detects `HintServiceMeow-LabAPI` or `HintServiceMeow-Exiled` via soft reflection (falling back to native LabAPI hints) so the per-second AFK countdown never flickers against **RespawnTimer**, **SpectatorList**, or **HelpSense**, and clears cleanly the instant the player moves.
- **Seamless Spectator Replacement**: Replaces AFK players (including SCPs and SCP-079) with the longest-waiting Spectator while preserving queue order (`SpectatorSinceUtc`), role, HP/MaxHP/AHP/HumeShield/stamina, position, look rotation, inventory items, firearm attachments/ammo, and SCP-079 XP/aux/camera.
- **AutoEvent Mini-Game Pause & Custom Role Support**: Automatically pauses AFK checks during active **AutoEvent** mini-games and supports **Serpent's Hand** (`UncomplicatedCustomRoles.dll`) and **UIU Rescue Squad** / EXILED custom roles & items (`Exiled.CustomRoles.dll`, `Exiled.CustomItems.dll`) via cached soft reflection.
- **Remote Admin Immunity & Kick Escalation**: Optionally ignores Remote Admin / Northwood staff (`ignore_remote_admin: true`) and kicks repeat AFK offenders after `num_before_kick`.

## Compatibility
| Integration | Mechanism | Requirement |
|---|---|---|
| **HintServiceMeow** (`LabAPI` / `Exiled`) | Soft reflection (`PlayerDisplay`) | Optional |
| **Serpent's Hand** (`UncomplicatedCustomRoles`) | Soft reflection (`SummonedCustomRole`) | Optional |
| **UIU Rescue Squad / EXILED CustomRoles** | Soft reflection (`Exiled.CustomRoles` / `Exiled.CustomItems`) | Optional |
| **AutoEvent** | Soft reflection pause check (`EventManager.CurrentEvent`) | Optional |

## Configuration (`LabAPI/configs/<port>/UltimateAFK/config.yml`)
```yaml
is_enabled: true
debug: false
afk_time: 60
grace_time: 15
num_before_kick: 2
try_replace: true
ignore_remote_admin: true
```

## Building
```powershell
.\build.ps1 -ManagedDir "C:\path\to\SCPSL_Data\Managed"
```
Outputs `bin\UltimateAFK.dll`.
