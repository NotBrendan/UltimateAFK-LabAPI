using System;
using System.Collections.Generic;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.Scp079Events;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using MEC;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using UnityEngine;
using LabLogger = LabApi.Features.Console.Logger;

namespace UltimateAFK
{
    internal sealed class PlayerActivityState
    {
        public Vector3 LastPosition;
        public Vector2 LastLookRotation;
        public Quaternion LastCameraRotation;
        public object LastScp079Camera;
        public float IdleSeconds;
        public DateTime SpectatorSinceUtc;
        public RoleTypeId LastRole;
        public bool IsReplacing;
        public bool InGraceWarning;
    }

    public sealed class AfkTracker
    {
        private const float PositionEpsilonSq = 0.04f; // ~0.2m movement threshold
        private const float LookEpsilonSq = 0.25f;     // ~0.5deg look rotation threshold
        private const float CameraAngleEpsilon = 1.0f;

        private readonly UltimateAfkPlugin _plugin;
        private readonly HintBridge _hints;
        private readonly Dictionary<int, PlayerActivityState> _states;
        private readonly Dictionary<string, int> _afkOffenses;
        private CoroutineHandle _tickHandle;
        private bool _eventsRegistered;
        private bool _lastAutoEventPaused;

        public AfkTracker(UltimateAfkPlugin plugin)
        {
            _plugin = plugin;
            _hints = new HintBridge();
            _states = new Dictionary<int, PlayerActivityState>();
            _afkOffenses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        private void LogDebug(string msg)
        {
            if (_plugin.Config != null && _plugin.Config.Debug)
                LabLogger.Debug("[UltimateAFK] " + msg, true);
        }

        public void RegisterEvents()
        {
            if (_eventsRegistered)
                return;
            _eventsRegistered = true;

            ServerEvents.RoundStarted += OnRoundStarted;
            ServerEvents.WaitingForPlayers += OnWaitingForPlayers;
            ServerEvents.RoundRestarted += OnRoundReset;
            ServerEvents.RoundEnded += OnRoundEnded;

            PlayerEvents.Joined += OnPlayerJoined;
            PlayerEvents.Left += OnPlayerLeft;
            PlayerEvents.ChangedRole += OnPlayerChangedRole;
            PlayerEvents.Spawned += OnPlayerSpawned;

            PlayerEvents.InteractedDoor += OnPlayerInteractedDoor;
            PlayerEvents.InteractedElevator += OnPlayerInteractedElevator;
            PlayerEvents.InteractedScp330 += OnPlayerInteractedScp330;
            PlayerEvents.InteractedWarheadLever += OnPlayerInteractedWarheadLever;
            PlayerEvents.InteractedLocker += OnPlayerInteractedLocker;
            PlayerEvents.InteractedGenerator += OnPlayerInteractedGenerator;
            PlayerEvents.ChangedItem += OnPlayerChangedItem;
            PlayerEvents.DroppedItem += OnPlayerDroppedItem;
            PlayerEvents.PickedUpItem += OnPlayerPickedUpItem;
            PlayerEvents.SearchingPickup += OnPlayerSearchingPickup;
            PlayerEvents.PickedUpAmmo += OnPlayerPickedUpAmmo;
            PlayerEvents.PickedUpArmor += OnPlayerPickedUpArmor;
            PlayerEvents.DroppedAmmo += OnPlayerDroppedAmmo;
            PlayerEvents.ThrewItem += OnPlayerThrewItem;
            PlayerEvents.InspectedItem += OnPlayerInspectedItem;
            PlayerEvents.UsingItem += OnPlayerUsingItem;
            PlayerEvents.UsedItem += OnPlayerUsedItem;
            PlayerEvents.ShotWeapon += OnPlayerShotWeapon;
            PlayerEvents.ReloadingWeapon += OnPlayerReloadingWeapon;
            PlayerEvents.AimedWeapon += OnPlayerAimedWeapon;
            PlayerEvents.ToggledFlashlight += OnPlayerToggledFlashlight;
            PlayerEvents.ToggledWeaponFlashlight += OnPlayerToggledWeaponFlashlight;
            PlayerEvents.ToggledRadio += OnPlayerToggledRadio;
            PlayerEvents.FlippedCoin += OnPlayerFlippedCoin;
            PlayerEvents.Jumped += OnPlayerJumped;
            PlayerEvents.MovementStateChanged += OnPlayerMovementStateChanged;
            PlayerEvents.UsedIntercom += OnPlayerUsedIntercom;
            PlayerEvents.SendingVoiceMessage += OnPlayerSendingVoiceMessage;

            Scp079Events.ChangedCamera += OnScp079ChangedCamera;
            Scp079Events.LockedDoor += OnScp079LockedDoor;
            Scp079Events.UnlockedDoor += OnScp079UnlockedDoor;
            Scp079Events.BlackedOutRoom += OnScp079BlackedOutRoom;
            Scp079Events.BlackedOutZone += OnScp079BlackedOutZone;
            Scp079Events.LockedDownRoom += OnScp079LockedDownRoom;
            Scp079Events.CancelledRoomLockdown += OnScp079CancelledRoomLockdown;
            Scp079Events.UsedTesla += OnScp079UsedTesla;
            Scp079Events.Pinged += OnScp079Pinged;
            Scp079Events.GainedExperience += OnScp079GainedExperience;

            if (Round.IsRoundInProgress)
                StartLoop();
        }

        public void UnregisterEvents()
        {
            if (!_eventsRegistered)
                return;
            _eventsRegistered = false;

            StopLoop();

            ServerEvents.RoundStarted -= OnRoundStarted;
            ServerEvents.WaitingForPlayers -= OnWaitingForPlayers;
            ServerEvents.RoundRestarted -= OnRoundReset;
            ServerEvents.RoundEnded -= OnRoundEnded;

            PlayerEvents.Joined -= OnPlayerJoined;
            PlayerEvents.Left -= OnPlayerLeft;
            PlayerEvents.ChangedRole -= OnPlayerChangedRole;
            PlayerEvents.Spawned -= OnPlayerSpawned;

            PlayerEvents.InteractedDoor -= OnPlayerInteractedDoor;
            PlayerEvents.InteractedElevator -= OnPlayerInteractedElevator;
            PlayerEvents.InteractedScp330 -= OnPlayerInteractedScp330;
            PlayerEvents.InteractedWarheadLever -= OnPlayerInteractedWarheadLever;
            PlayerEvents.InteractedLocker -= OnPlayerInteractedLocker;
            PlayerEvents.InteractedGenerator -= OnPlayerInteractedGenerator;
            PlayerEvents.ChangedItem -= OnPlayerChangedItem;
            PlayerEvents.DroppedItem -= OnPlayerDroppedItem;
            PlayerEvents.PickedUpItem -= OnPlayerPickedUpItem;
            PlayerEvents.SearchingPickup -= OnPlayerSearchingPickup;
            PlayerEvents.PickedUpAmmo -= OnPlayerPickedUpAmmo;
            PlayerEvents.PickedUpArmor -= OnPlayerPickedUpArmor;
            PlayerEvents.DroppedAmmo -= OnPlayerDroppedAmmo;
            PlayerEvents.ThrewItem -= OnPlayerThrewItem;
            PlayerEvents.InspectedItem -= OnPlayerInspectedItem;
            PlayerEvents.UsingItem -= OnPlayerUsingItem;
            PlayerEvents.UsedItem -= OnPlayerUsedItem;
            PlayerEvents.ShotWeapon -= OnPlayerShotWeapon;
            PlayerEvents.ReloadingWeapon -= OnPlayerReloadingWeapon;
            PlayerEvents.AimedWeapon -= OnPlayerAimedWeapon;
            PlayerEvents.ToggledFlashlight -= OnPlayerToggledFlashlight;
            PlayerEvents.ToggledWeaponFlashlight -= OnPlayerToggledWeaponFlashlight;
            PlayerEvents.ToggledRadio -= OnPlayerToggledRadio;
            PlayerEvents.FlippedCoin -= OnPlayerFlippedCoin;
            PlayerEvents.Jumped -= OnPlayerJumped;
            PlayerEvents.MovementStateChanged -= OnPlayerMovementStateChanged;
            PlayerEvents.UsedIntercom -= OnPlayerUsedIntercom;
            PlayerEvents.SendingVoiceMessage -= OnPlayerSendingVoiceMessage;

            Scp079Events.ChangedCamera -= OnScp079ChangedCamera;
            Scp079Events.LockedDoor -= OnScp079LockedDoor;
            Scp079Events.UnlockedDoor -= OnScp079UnlockedDoor;
            Scp079Events.BlackedOutRoom -= OnScp079BlackedOutRoom;
            Scp079Events.BlackedOutZone -= OnScp079BlackedOutZone;
            Scp079Events.LockedDownRoom -= OnScp079LockedDownRoom;
            Scp079Events.CancelledRoomLockdown -= OnScp079CancelledRoomLockdown;
            Scp079Events.UsedTesla -= OnScp079UsedTesla;
            Scp079Events.Pinged -= OnScp079Pinged;
            Scp079Events.GainedExperience -= OnScp079GainedExperience;

            ClearAllGraceHints();
            _hints.ResetAll();
            _states.Clear();
            _afkOffenses.Clear();
        }

        private void StartLoop()
        {
            StopLoop();
            _tickHandle = Timing.RunCoroutine(TickLoop());
            LogDebug("AFK monitoring loop started.");
        }

        private void StopLoop()
        {
            if (_tickHandle.IsRunning)
                Timing.KillCoroutines(_tickHandle);
            _tickHandle = default(CoroutineHandle);
        }

        private PlayerActivityState GetOrCreateState(Player player)
        {
            PlayerActivityState st;
            if (!_states.TryGetValue(player.PlayerId, out st))
            {
                st = new PlayerActivityState();
                st.SpectatorSinceUtc = DateTime.UtcNow;
                st.LastRole = player.Role;
                SnapshotPose(player, st);
                _states[player.PlayerId] = st;
            }
            return st;
        }

        private void ClearGraceIfNeeded(Player player, PlayerActivityState st)
        {
            if (st != null && st.InGraceWarning)
            {
                st.InGraceWarning = false;
                if (player != null && !player.IsDestroyed)
                    _hints.ClearPersistent(player);
            }
        }

        private void ClearAllGraceHints()
        {
            foreach (Player p in Player.ReadyList)
            {
                if (p != null && !p.IsDestroyed)
                    _hints.ClearPersistent(p);
            }
        }

        private static Vector2 SafeLookRotation(Player player)
        {
            if (player == null || player.IsDestroyed)
                return Vector2.zero;

            try
            {
                if (!(player.RoleBase is IFpcRole))
                    return Vector2.zero;

                return player.LookRotation;
            }
            catch
            {
                return Vector2.zero;
            }
        }

        private static Quaternion SafeCameraRotation(Player player)
        {
            if (player == null || player.IsDestroyed)
                return Quaternion.identity;

            try
            {
                return player.Camera != null ? player.Camera.rotation : Quaternion.identity;
            }
            catch
            {
                return Quaternion.identity;
            }
        }

        private static void SnapshotPose(Player player, PlayerActivityState st)
        {
            if (player == null || player.IsDestroyed)
                return;
            try
            {
                st.LastPosition = player.Position;
            }
            catch
            {
                st.LastPosition = Vector3.zero;
            }
            st.LastLookRotation = SafeLookRotation(player);
            st.LastCameraRotation = SafeCameraRotation(player);
            st.LastScp079Camera = player.Role == RoleTypeId.Scp079 ? PlayerSnapshot.TryGetScp079Camera(player) : null;
        }

        private void MarkActive(Player player)
        {
            if (player == null || player.IsDestroyed || !player.IsReady)
                return;
            PlayerActivityState st = GetOrCreateState(player);
            st.IdleSeconds = 0f;
            ClearGraceIfNeeded(player, st);
            SnapshotPose(player, st);
        }

        private void ResetState(Player player)
        {
            if (player == null || player.IsDestroyed)
                return;
            PlayerActivityState st = GetOrCreateState(player);
            st.IdleSeconds = 0f;
            ClearGraceIfNeeded(player, st);
            if (player.Role == RoleTypeId.Spectator && st.LastRole != RoleTypeId.Spectator)
                st.SpectatorSinceUtc = DateTime.UtcNow;
            st.LastRole = player.Role;
            SnapshotPose(player, st);
        }

        private bool ShouldIgnore(Player player)
        {
            if (player == null || player.IsDestroyed || !player.IsReady)
                return true;
            if (player.IsDummy || player.IsNpc || player.IsHost)
                return true;
            if (!player.IsAlive)
                return true;
            if (player.IsOverwatchEnabled || player.IsGodModeEnabled || player.IsNoclipEnabled)
                return true;

            Config cfg = _plugin.Config;
            if (cfg != null && cfg.IgnoreRemoteAdmin && (player.RemoteAdminAccess || player.IsNorthwoodStaff || player.IsGlobalModerator))
                return true;

            // Plain Tutorial players (e.g. staff/staging) are ignored, while custom roles built on Tutorial (like Serpent's Hand) ARE tracked.
            if (player.Role == RoleTypeId.Tutorial && !CustomRoleBridge.HasCustomRole(player))
                return true;

            return false;
        }

        private static bool HasMovedOrRotated(Player player, PlayerActivityState st)
        {
            Vector3 posDelta = player.Position - st.LastPosition;
            if (posDelta.sqrMagnitude > PositionEpsilonSq)
                return true;

            Vector2 lookDelta = SafeLookRotation(player) - st.LastLookRotation;
            if (lookDelta.sqrMagnitude > LookEpsilonSq)
                return true;

            if (player.Camera != null && Quaternion.Angle(SafeCameraRotation(player), st.LastCameraRotation) > CameraAngleEpsilon)
                return true;

            if (player.Role == RoleTypeId.Scp079)
            {
                object cam = PlayerSnapshot.TryGetScp079Camera(player);
                if (!object.Equals(cam, st.LastScp079Camera))
                    return true;
            }

            if (player.IsSpeaking)
                return true;

            return false;
        }

        private IEnumerator<float> TickLoop()
        {
            for (;;)
            {
                yield return Timing.WaitForSeconds(1f);

                try
                {
                    TickOnce();
                }
                catch (Exception ex)
                {
                    LabLogger.Warn("[UltimateAFK] Tick error: " + ex.Message);
                }
            }
        }

        private void TickOnce()
        {
            Config cfg = _plugin.Config;
            if (cfg == null || !cfg.IsEnabled || !Round.IsRoundInProgress)
                return;

            if (CustomRoleBridge.IsAutoEventRunning())
            {
                if (!_lastAutoEventPaused)
                {
                    _lastAutoEventPaused = true;
                    ClearAllGraceHints();
                    foreach (KeyValuePair<int, PlayerActivityState> kv in _states)
                        kv.Value.InGraceWarning = false;
                    LogDebug("AutoEvent mini-game active; pausing AFK checks.");
                }
                return;
            }
            if (_lastAutoEventPaused)
            {
                _lastAutoEventPaused = false;
                LogDebug("AutoEvent mini-game ended; resuming AFK checks.");
            }

            int afkThreshold = Math.Max(5, cfg.AfkTime);
            int graceDuration = Math.Max(1, cfg.GraceTime);
            int totalThreshold = afkThreshold + graceDuration;

            List<Player> players = new List<Player>(Player.ReadyList);
            for (int i = 0; i < players.Count; i++)
            {
                Player p = players[i];
                if (p == null || p.IsDestroyed || !p.IsReady || p.IsDummy || p.IsNpc || p.IsHost)
                    continue;

                PlayerActivityState st = GetOrCreateState(p);
                if (st.IsReplacing)
                    continue;

                if (p.Role == RoleTypeId.Spectator)
                {
                    st.IdleSeconds = 0f;
                    ClearGraceIfNeeded(p, st);
                    continue;
                }

                if (ShouldIgnore(p))
                {
                    st.IdleSeconds = 0f;
                    ClearGraceIfNeeded(p, st);
                    SnapshotPose(p, st);
                    continue;
                }

                if (HasMovedOrRotated(p, st))
                {
                    st.IdleSeconds = 0f;
                    ClearGraceIfNeeded(p, st);
                    SnapshotPose(p, st);
                    continue;
                }

                st.IdleSeconds += 1f;

                if (st.IdleSeconds >= afkThreshold && st.IdleSeconds < totalThreshold)
                {
                    int remaining = Math.Max(1, (int)Math.Ceiling(totalThreshold - st.IdleSeconds));
                    string hint = string.Format(
                        "<color=#ff4444><b>AFK WARNING</b></color>\nMove or interact within <color=#ffd166><b>{0}s</b></color> or you will be moved to Spectator!",
                        remaining);
                    st.InGraceWarning = true;
                    _hints.ShowPersistent(p, hint);
                }
                else if (st.IdleSeconds >= totalThreshold)
                {
                    ClearGraceIfNeeded(p, st);
                    HandleAfkPlayer(p, st);
                }
            }
        }

        private Player FindReplacementSpectator(Player afkPlayer)
        {
            Player best = null;
            DateTime bestSince = DateTime.MaxValue;

            foreach (Player candidate in Player.ReadyList)
            {
                if (candidate == null || candidate.IsDestroyed || !candidate.IsReady)
                    continue;
                if (candidate == afkPlayer)
                    continue;
                if (candidate.IsDummy || candidate.IsNpc || candidate.IsHost)
                    continue;
                if (candidate.IsOverwatchEnabled)
                    continue;
                if (candidate.Role != RoleTypeId.Spectator)
                    continue;

                PlayerActivityState candState = GetOrCreateState(candidate);
                if (candState.IsReplacing)
                    continue;

                if (best == null || candState.SpectatorSinceUtc < bestSince)
                {
                    best = candidate;
                    bestSince = candState.SpectatorSinceUtc;
                }
            }

            return best;
        }

        private void HandleAfkPlayer(Player afkPlayer, PlayerActivityState st)
        {
            st.IsReplacing = true;
            try
            {
                Config cfg = _plugin.Config;
                PlayerSnapshot snap = PlayerSnapshot.Capture(afkPlayer, LogDebug);
                Player replacement = (cfg != null && cfg.TryReplace) ? FindReplacementSpectator(afkPlayer) : null;

                LogDebug(string.Format(
                    "Player {0} ({1}) exceeded AFK threshold as {2}. Replacement: {3}",
                    afkPlayer.Nickname,
                    afkPlayer.UserId,
                    snap.DisplayRoleName,
                    replacement != null ? replacement.Nickname : "none"));

                // Clear inventory first so neither SetRole nor EXILED RemovalKillsPlayer scatters duplicate items on the floor.
                afkPlayer.ClearInventory(true, true);
                CustomRoleBridge.DetachUcrFromPlayer(afkPlayer, snap.CustomRoles, LogDebug);
                afkPlayer.SetRole(RoleTypeId.Spectator, RoleChangeReason.RemoteAdmin, RoleSpawnFlags.None);
                // Detach EXILED custom roles after moving to Spectator so RemovalKillsPlayer never kills/ragdolls the AFK player.
                CustomRoleBridge.DetachExiledFromPlayer(afkPlayer, snap.CustomRoles, LogDebug);

                st.IdleSeconds = 0f;
                st.LastRole = RoleTypeId.Spectator;
                st.SpectatorSinceUtc = DateTime.UtcNow;

                int offenses = 0;
                if (!string.IsNullOrEmpty(afkPlayer.UserId))
                {
                    _afkOffenses.TryGetValue(afkPlayer.UserId, out offenses);
                    offenses++;
                    _afkOffenses[afkPlayer.UserId] = offenses;
                }

                if (cfg != null && cfg.NumBeforeKick > 0 && offenses >= cfg.NumBeforeKick)
                {
                    if (!string.IsNullOrEmpty(afkPlayer.UserId))
                        _afkOffenses.Remove(afkPlayer.UserId);

                    LabLogger.Info(string.Format("[UltimateAFK] Kicking {0} ({1}) after {2} AFK offense(s).", afkPlayer.Nickname, afkPlayer.UserId, offenses));
                    afkPlayer.Kick("You were kicked for being AFK too many times.");
                }
                else
                {
                    _hints.ShowNotice(afkPlayer, "<color=#ff5555><b>You were moved to Spectator for being AFK.</b></color>", 6f);
                }

                if (replacement != null && !replacement.IsDestroyed)
                {
                    PlayerActivityState repState = GetOrCreateState(replacement);
                    repState.IsReplacing = true;
                    try
                    {
                        snap.ApplyTo(replacement, LogDebug, delegate
                        {
                            repState.IdleSeconds = 0f;
                            repState.LastRole = replacement.Role;
                            SnapshotPose(replacement, repState);
                            repState.IsReplacing = false;
                        });
                        _hints.ShowNotice(
                            replacement,
                            string.Format("<color=#4ade80><b>AFK Replacement</b></color>\nYou replaced an AFK player as <color=#ffd166><b>{0}</b></color>!", snap.DisplayRoleName),
                            6f);
                        LabLogger.Info(string.Format("[UltimateAFK] Replaced AFK {0} ({1}) with Spectator {2}.", afkPlayer.Nickname, snap.DisplayRoleName, replacement.Nickname));
                    }
                    catch
                    {
                        repState.IsReplacing = false;
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                LabLogger.Error("[UltimateAFK] Error handling AFK player: " + ex);
            }
            finally
            {
                st.IsReplacing = false;
            }
        }

        // --- Server Event Handlers ---
        private void OnRoundStarted()
        {
            _hints.ResetAll();
            _hints.ResetProbe();
            CustomRoleBridge.ResetCache();
            foreach (Player p in Player.ReadyList)
                ResetState(p);
            StartLoop();
        }

        private void OnWaitingForPlayers()
        {
            StopLoop();
            ClearAllGraceHints();
            _hints.ResetAll();
            _states.Clear();
        }

        private void OnRoundReset()
        {
            StopLoop();
            ClearAllGraceHints();
            _hints.ResetAll();
            _states.Clear();
        }

        private void OnRoundEnded(RoundEndedEventArgs ev)
        {
            StopLoop();
            ClearAllGraceHints();
            _hints.ResetAll();
        }

        // --- Player Event Handlers ---
        private void OnPlayerJoined(PlayerJoinedEventArgs ev)
        {
            ResetState(ev.Player);
        }

        private void OnPlayerLeft(PlayerLeftEventArgs ev)
        {
            if (ev.Player != null)
            {
                _hints.ClearTracked(ev.Player.PlayerId);
                _states.Remove(ev.Player.PlayerId);
            }
        }

        private void OnPlayerChangedRole(PlayerChangedRoleEventArgs ev)
        {
            ResetState(ev.Player);
        }

        private void OnPlayerSpawned(PlayerSpawnedEventArgs ev)
        {
            ResetState(ev.Player);
        }

        private void OnPlayerInteractedDoor(PlayerInteractedDoorEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerInteractedElevator(PlayerInteractedElevatorEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerInteractedScp330(PlayerInteractedScp330EventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerInteractedWarheadLever(PlayerInteractedWarheadLeverEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerInteractedLocker(PlayerInteractedLockerEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerInteractedGenerator(PlayerInteractedGeneratorEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerChangedItem(PlayerChangedItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerDroppedItem(PlayerDroppedItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerPickedUpItem(PlayerPickedUpItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerSearchingPickup(PlayerSearchingPickupEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerPickedUpAmmo(PlayerPickedUpAmmoEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerPickedUpArmor(PlayerPickedUpArmorEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerDroppedAmmo(PlayerDroppedAmmoEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerThrewItem(PlayerThrewItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerInspectedItem(PlayerInspectedItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerUsingItem(PlayerUsingItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerUsedItem(PlayerUsedItemEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerShotWeapon(PlayerShotWeaponEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerReloadingWeapon(PlayerReloadingWeaponEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerAimedWeapon(PlayerAimedWeaponEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerToggledFlashlight(PlayerToggledFlashlightEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerToggledWeaponFlashlight(PlayerToggledWeaponFlashlightEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerToggledRadio(PlayerToggledRadioEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerFlippedCoin(PlayerFlippedCoinEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerJumped(PlayerJumpedEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerMovementStateChanged(PlayerMovementStateChangedEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerUsedIntercom(PlayerUsedIntercomEventArgs ev) { MarkActive(ev.Player); }
        private void OnPlayerSendingVoiceMessage(PlayerSendingVoiceMessageEventArgs ev) { MarkActive(ev.Player); }

        // --- SCP-079 Event Handlers ---
        private void OnScp079ChangedCamera(Scp079ChangedCameraEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079LockedDoor(Scp079LockedDoorEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079UnlockedDoor(Scp079UnlockedDoorEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079BlackedOutRoom(Scp079BlackedOutRoomEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079BlackedOutZone(Scp079BlackedOutZoneEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079LockedDownRoom(Scp079LockedDownRoomEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079CancelledRoomLockdown(Scp079CancelledRoomLockdownEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079UsedTesla(Scp079UsedTeslaEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079Pinged(Scp079PingedEventArgs ev) { MarkActive(ev.Player); }
        private void OnScp079GainedExperience(Scp079GainedExperienceEventArgs ev) { MarkActive(ev.Player); }
    }
}
