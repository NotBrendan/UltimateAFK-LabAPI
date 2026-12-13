using System;
using System.Collections.Generic;
using System.Reflection;
using InventorySystem.Items;
using InventorySystem.Items.Usables.Scp330;
using LabApi.Features.Wrappers;
using MEC;
using PlayerRoles;
using UnityEngine;

namespace UltimateAFK
{
    public sealed class CapturedItem
    {
        public ItemType Type;
        public bool WasEquipped;
        public bool IsArmor;
        public bool IsFirearm;
        public uint AttachmentsCode;
        public int StoredAmmo;
        public int ChamberedAmmo;
        public bool MagazineInserted;
        public bool FlashlightEnabled;
        public bool IsScp330;
        public List<CandyKindID> Candies;
        public object ExiledCustomItem;
    }

    public sealed class PlayerSnapshot
    {
        public RoleTypeId Role;
        public Vector3 Position;
        public Vector2 LookRotation;
        public float Health;
        public float MaxHealth;
        public float ArtificialHealth;
        public float HumeShield;
        public float StaminaRemaining;
        public List<CapturedItem> Items;
        public Dictionary<ItemType, ushort> Ammo;

        // SCP-079 state captured via reflection to avoid compile-time DIM references
        public bool IsScp079;
        public object Scp079Camera;
        public int Scp079TotalExp;
        public float Scp079CurrentAux;

        public CustomRoleSnapshot CustomRoles;

        public PlayerSnapshot()
        {
            Items = new List<CapturedItem>();
            Ammo = new Dictionary<ItemType, ushort>();
        }

        public string DisplayRoleName
        {
            get
            {
                if (CustomRoles != null && !string.IsNullOrEmpty(CustomRoles.DisplayName))
                    return CustomRoles.DisplayName;
                return Role.ToString();
            }
        }

        public static PlayerSnapshot Capture(Player player, Action<string> logDebug)
        {
            PlayerSnapshot snap = new PlayerSnapshot();
            snap.Role = player.Role;
            snap.Position = player.Position;
            snap.LookRotation = player.LookRotation;
            snap.Health = player.Health;
            snap.MaxHealth = player.MaxHealth;
            snap.ArtificialHealth = player.ArtificialHealth;
            snap.HumeShield = player.HumeShield;
            snap.StaminaRemaining = player.StaminaRemaining;
            snap.IsScp079 = player.Role == RoleTypeId.Scp079;

            snap.CustomRoles = CustomRoleBridge.Capture(player, logDebug);

            if (snap.IsScp079)
            {
                CaptureScp079State(player, snap, logDebug);
            }
            else
            {
                ushort equippedSerial = player.CurrentItem != null ? player.CurrentItem.Serial : (ushort)0;
                foreach (Item item in player.Items)
                {
                    if (item == null || item.IsDestroyed)
                        continue;

                    CapturedItem ci = new CapturedItem();
                    ci.Type = item.Type;
                    ci.WasEquipped = equippedSerial != 0 && item.Serial == equippedSerial;
                    ci.IsArmor = item is BodyArmorItem;
                    ci.ExiledCustomItem = CustomRoleBridge.TryCaptureExiledCustomItem(item.Serial, logDebug);

                    FirearmItem firearm = item as FirearmItem;
                    if (firearm != null)
                    {
                        ci.IsFirearm = true;
                        ci.AttachmentsCode = firearm.AttachmentsCode;
                        ci.StoredAmmo = firearm.StoredAmmo;
                        ci.ChamberedAmmo = firearm.ChamberedAmmo;
                        ci.MagazineInserted = firearm.MagazineInserted;
                        ci.FlashlightEnabled = firearm.FlashlightEnabled;
                    }
                    else
                    {
                        Scp330Item scp330 = item as Scp330Item;
                        if (scp330 != null && scp330.Candies != null && scp330.Candies.Count > 0)
                        {
                            ci.IsScp330 = true;
                            ci.Candies = new List<CandyKindID>(scp330.Candies);
                        }
                    }
                    snap.Items.Add(ci);
                }

                if (player.Ammo != null)
                {
                    foreach (KeyValuePair<ItemType, ushort> kvp in player.Ammo)
                    {
                        if (kvp.Value > 0)
                            snap.Ammo[kvp.Key] = kvp.Value;
                    }
                }
            }

            return snap;
        }

        public void ApplyTo(Player replacement, Action<string> logDebug, Action onComplete)
        {
            if (replacement == null || replacement.IsDestroyed)
            {
                if (onComplete != null)
                    onComplete();
                return;
            }

            bool customApplied = false;
            if (CustomRoles != null && CustomRoles.HasAny)
            {
                customApplied = CustomRoleBridge.ApplyToReplacement(replacement, CustomRoles, logDebug);
            }

            if (customApplied)
            {
                Timing.CallDelayed(0.45f, delegate
                {
                    RestoreLiveState(replacement, true, logDebug, onComplete);
                });
                return;
            }

            replacement.SetRole(Role, RoleChangeReason.RemoteAdmin, RoleSpawnFlags.None);
            Timing.CallDelayed(0.25f, delegate
            {
                RestoreLiveState(replacement, false, logDebug, onComplete);
            });
        }

        private void RestoreLiveState(Player replacement, bool hadCustomRole, Action<string> logDebug, Action onComplete)
        {
            try
            {
                if (replacement == null || replacement.IsDestroyed || !replacement.IsAlive)
                    return;

                if (IsScp079)
                {
                    RestoreScp079State(replacement, this, logDebug);
                    replacement.LookRotation = LookRotation;
                    return;
                }

                replacement.Position = Position;
                replacement.LookRotation = LookRotation;

                if (MaxHealth > 0f && !hadCustomRole)
                    replacement.MaxHealth = MaxHealth;

                if (Health > 0f)
                {
                    float maxAllowed = replacement.MaxHealth > 0f ? replacement.MaxHealth : MaxHealth;
                    float targetHp = maxAllowed > 0f ? Math.Min(Health, maxAllowed) : Health;
                    if (targetHp < 1f)
                        targetHp = 1f;
                    replacement.Health = targetHp;
                }

                if (ArtificialHealth > 0f)
                    replacement.ArtificialHealth = ArtificialHealth;
                if (HumeShield > 0f)
                    replacement.HumeShield = HumeShield;
                if (StaminaRemaining >= 0f)
                    replacement.StaminaRemaining = StaminaRemaining;

                if (hadCustomRole || replacement.IsHuman || Items.Count > 0 || Ammo.Count > 0)
                {
                    replacement.ClearInventory(true, true);

                    Item toEquip = null;

                    // Restore body armor first so inventory/ammo capacity limits apply cleanly.
                    for (int i = 0; i < Items.Count; i++)
                    {
                        CapturedItem ci = Items[i];
                        if (!ci.IsArmor)
                            continue;
                        Item addedArmor = replacement.AddItem(ci.Type, ItemAddReason.AdminCommand);
                        if (addedArmor != null && ci.WasEquipped)
                            toEquip = addedArmor;
                    }

                    for (int i = 0; i < Items.Count; i++)
                    {
                        CapturedItem ci = Items[i];
                        if (ci.IsArmor)
                            continue;

                        if (ci.ExiledCustomItem != null && CustomRoleBridge.TryGiveExiledCustomItem(replacement, ci.ExiledCustomItem, logDebug))
                            continue;

                        Item added = replacement.AddItem(ci.Type, ItemAddReason.AdminCommand);
                        if (added == null)
                            continue;

                        if (ci.IsFirearm)
                        {
                            FirearmItem firearm = added as FirearmItem;
                            if (firearm != null)
                            {
                                try
                                {
                                    firearm.AttachmentsCode = firearm.ValidateAttachmentsCode(ci.AttachmentsCode);
                                    firearm.MagazineInserted = ci.MagazineInserted;
                                    firearm.StoredAmmo = ci.StoredAmmo;
                                    firearm.ChamberedAmmo = ci.ChamberedAmmo;
                                    firearm.FlashlightEnabled = ci.FlashlightEnabled;
                                }
                                catch (Exception ex)
                                {
                                    if (logDebug != null)
                                        logDebug("Firearm state restore warning: " + ex.Message);
                                }
                            }
                        }
                        else if (ci.IsScp330 && ci.Candies != null && ci.Candies.Count > 0)
                        {
                            Scp330Item scp330 = added as Scp330Item;
                            if (scp330 != null)
                            {
                                try
                                {
                                    scp330.SetCandies(ci.Candies, true);
                                }
                                catch (Exception ex)
                                {
                                    if (logDebug != null)
                                        logDebug("SCP-330 candy restore warning: " + ex.Message);
                                }
                            }
                        }

                        if (ci.WasEquipped)
                            toEquip = added;
                    }

                    foreach (KeyValuePair<ItemType, ushort> kvp in Ammo)
                    {
                        replacement.SetAmmo(kvp.Key, kvp.Value);
                    }

                    if (toEquip != null)
                        replacement.CurrentItem = toEquip;
                }
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("Error restoring player snapshot: " + ex.Message);
            }
            finally
            {
                if (onComplete != null)
                    onComplete();
            }
        }

        public static object TryGetScp079Camera(Player player)
        {
            if (player == null || player.RoleBase == null)
                return null;
            try
            {
                object[] subs = GetSubroutines(player.RoleBase);
                if (subs == null)
                    return null;
                for (int i = 0; i < subs.Length; i++)
                {
                    object sub = subs[i];
                    if (sub == null)
                        continue;
                    if (sub.GetType().Name.IndexOf("CurrentCameraSync", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo prop = sub.GetType().GetProperty("CurrentCamera", BindingFlags.Public | BindingFlags.Instance);
                        if (prop != null)
                            return prop.GetValue(sub, null);
                    }
                }
            }
            catch
            {
                // Ignore reflection failure.
            }
            return null;
        }

        private static object[] GetSubroutines(PlayerRoleBase roleBase)
        {
            if (roleBase == null)
                return null;
            PropertyInfo modProp = roleBase.GetType().GetProperty("SubroutineModule", BindingFlags.Public | BindingFlags.Instance);
            if (modProp == null)
                return null;
            object mod = modProp.GetValue(roleBase, null);
            if (mod == null)
                return null;
            FieldInfo allField = mod.GetType().GetField("AllSubroutines", BindingFlags.Public | BindingFlags.Instance);
            if (allField == null)
                return null;
            return allField.GetValue(mod) as object[];
        }

        private static void CaptureScp079State(Player player, PlayerSnapshot snap, Action<string> logDebug)
        {
            try
            {
                object[] subs = GetSubroutines(player.RoleBase);
                if (subs == null)
                    return;

                for (int i = 0; i < subs.Length; i++)
                {
                    object sub = subs[i];
                    if (sub == null)
                        continue;
                    string typeName = sub.GetType().Name;
                    if (typeName.IndexOf("CurrentCameraSync", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo p = sub.GetType().GetProperty("CurrentCamera", BindingFlags.Public | BindingFlags.Instance);
                        if (p != null)
                            snap.Scp079Camera = p.GetValue(sub, null);
                    }
                    else if (typeName.IndexOf("TierManager", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo p = sub.GetType().GetProperty("TotalExp", BindingFlags.Public | BindingFlags.Instance);
                        if (p != null)
                        {
                            object v = p.GetValue(sub, null);
                            if (v is int)
                                snap.Scp079TotalExp = (int)v;
                        }
                    }
                    else if (typeName.IndexOf("AuxManager", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo p = sub.GetType().GetProperty("CurrentAux", BindingFlags.Public | BindingFlags.Instance);
                        if (p != null)
                        {
                            object v = p.GetValue(sub, null);
                            if (v is float)
                                snap.Scp079CurrentAux = (float)v;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("SCP-079 capture warning: " + ex.Message);
            }
        }

        private static void RestoreScp079State(Player replacement, PlayerSnapshot snap, Action<string> logDebug)
        {
            try
            {
                object[] subs = GetSubroutines(replacement.RoleBase);
                if (subs == null)
                    return;

                for (int i = 0; i < subs.Length; i++)
                {
                    object sub = subs[i];
                    if (sub == null)
                        continue;
                    string typeName = sub.GetType().Name;
                    if (typeName.IndexOf("TierManager", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo p = sub.GetType().GetProperty("TotalExp", BindingFlags.Public | BindingFlags.Instance);
                        if (p != null && p.CanWrite)
                            p.SetValue(sub, snap.Scp079TotalExp, null);
                    }
                    else if (typeName.IndexOf("AuxManager", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        PropertyInfo p = sub.GetType().GetProperty("CurrentAux", BindingFlags.Public | BindingFlags.Instance);
                        if (p != null && p.CanWrite)
                            p.SetValue(sub, snap.Scp079CurrentAux, null);
                    }
                    else if (typeName.IndexOf("CurrentCameraSync", StringComparison.OrdinalIgnoreCase) >= 0 && snap.Scp079Camera != null)
                    {
                        PropertyInfo p = sub.GetType().GetProperty("CurrentCamera", BindingFlags.Public | BindingFlags.Instance);
                        if (p != null && p.CanWrite)
                            p.SetValue(sub, snap.Scp079Camera, null);
                    }
                }
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("SCP-079 restore warning: " + ex.Message);
            }
        }
    }
}
