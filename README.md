# UltimateAFK-LabAPI

Modern SCP: Secret Laboratory **LabAPI 1.1.7** rewrite of Ultimate-AFK in C# (.NET Framework 4.8 / `csc.exe`).

## Features
- **Full Activity Tracking**: Monitors position, look rotation, camera rotation, voice chat, item/door/elevator/warhead/intercom interactions, and **SCP-079** camera switches, door locks, blackouts, lockdowns, pings, Tesla usage, and XP gain.
- **Grace Period Countdown Hint**: Displays a live per-second HUD countdown hint during `grace_time` before moving the player to Spectator.
- **Seamless Spectator Replacement**: Replaces AFK players (including SCPs and SCP-079) with the longest-waiting Spectator while preserving role, HP/MaxHP/AHP/HumeShield/stamina, position, look rotation, inventory items, firearm attachments/ammo, and SCP-079 XP/aux/camera.
- **Soft-Reflection Custom Role Support**: Supports **Serpent's Hand** (`UncomplicatedCustomRoles.dll`) and **UIU Rescue Squad** / EXILED custom roles (`Exiled.CustomRoles.dll`) with zero hard DLL dependencies so swapped Spectators cleanly inherit the custom role and live state.
- **Remote Admin Immunity & Kick Escalation**: Optionally ignores Remote Admin / Northwood staff (`ignore_remote_admin: true`) and kicks repeat AFK offenders after `num_before_kick`.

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
