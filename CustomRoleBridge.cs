using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using LabApi.Features.Wrappers;

namespace UltimateAFK
{
    public sealed class CustomRoleSnapshot
    {
        public object UcrRole;
        public object UcrSummoned;
        public List<object> ExiledRoles;
        public string DisplayName;

        public CustomRoleSnapshot()
        {
            ExiledRoles = new List<object>();
        }

        public bool HasAny
        {
            get { return UcrRole != null || (ExiledRoles != null && ExiledRoles.Count > 0); }
        }
    }

    /// <summary>
    /// Soft-reflection bridge supporting Serpent's Hand (UncomplicatedCustomRoles.dll)
    /// and UIU Rescue Squad / EXILED CustomRoles (Exiled.CustomRoles.dll) without
    /// hard compile-time assembly references.
    /// </summary>
    public static class CustomRoleBridge
    {
        private static bool _ucrSearched;
        private static Type _ucrSummonedType;
        private static MethodInfo _ucrSummonedGetPlayer;
        private static MethodInfo _ucrSummonedGetHub;
        private static PropertyInfo _ucrSummonedIsValid;
        private static PropertyInfo _ucrSummonedRoleProp;
        private static MethodInfo _ucrSummonedRemove;
        private static MethodInfo _ucrSummonedSummon;
        private static MethodInfo _ucrPlayerExtSetSync;
        private static MethodInfo _ucrPlayerExtSet;
        private static MethodInfo _ucrPlayerExtTryRemove;
        private static PropertyInfo _ucrICustomRoleName;

        private static bool _exiledSearched;
        private static MethodInfo _exiledPlayerGetHub;
        private static MethodInfo _exiledPlayerGetLabApi;
        private static MethodInfo _exiledExtGetCustomRoles;
        private static PropertyInfo _exiledCustomRoleName;
        private static MethodInfo _exiledCustomRoleAdd;
        private static MethodInfo _exiledCustomRoleRemove;

        private static MethodInfo _exiledItemGetSerial;
        private static MethodInfo _exiledCustomItemTryGet;
        private static MethodInfo _exiledCustomItemGive;

        private static bool _autoEventSearched;
        private static PropertyInfo _autoEventCurrentProp;

        public static void ResetCache()
        {
            if (_ucrSummonedType == null)
                _ucrSearched = false;
            if (_exiledExtGetCustomRoles == null)
                _exiledSearched = false;
            if (_autoEventCurrentProp == null)
                _autoEventSearched = false;
        }

        private static Assembly FindLoadedAssembly(string simpleName)
        {
            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loaded.Length; i++)
            {
                Assembly asm = loaded[i];
                if (asm == null)
                    continue;
                AssemblyName an = asm.GetName();
                if (an != null && string.Equals(an.Name, simpleName, StringComparison.OrdinalIgnoreCase))
                    return asm;
            }
            return null;
        }

        private static void EnsureUcrResolved()
        {
            if (_ucrSearched || _ucrSummonedType != null)
                return;

            Assembly ucrAsm = FindLoadedAssembly("UncomplicatedCustomRoles");
            if (ucrAsm == null)
            {
                _ucrSearched = true;
                return;
            }

            _ucrSearched = true;
            _ucrSummonedType = ucrAsm.GetType("UncomplicatedCustomRoles.API.Features.SummonedCustomRole", false);
            Type playerExtType = ucrAsm.GetType("UncomplicatedCustomRoles.Extensions.PlayerExtension", false);
            Type iCustomRoleType = ucrAsm.GetType("UncomplicatedCustomRoles.API.Interfaces.ICustomRole", false);

            if (_ucrSummonedType != null)
            {
                _ucrSummonedGetPlayer = _ucrSummonedType.GetMethod(
                    "Get",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(Player) },
                    null);
                _ucrSummonedGetHub = _ucrSummonedType.GetMethod(
                    "Get",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(ReferenceHub) },
                    null);
                _ucrSummonedIsValid = _ucrSummonedType.GetProperty("IsValid", BindingFlags.Public | BindingFlags.Instance);
                _ucrSummonedRoleProp = _ucrSummonedType.GetProperty("Role", BindingFlags.Public | BindingFlags.Instance);
                _ucrSummonedRemove = _ucrSummonedType.GetMethod("Remove", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

                if (iCustomRoleType != null)
                {
                    _ucrSummonedSummon = _ucrSummonedType.GetMethod(
                        "Summon",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new Type[] { typeof(Player), iCustomRoleType },
                        null);
                    _ucrICustomRoleName = iCustomRoleType.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance);
                }
            }

            if (playerExtType != null && iCustomRoleType != null)
            {
                _ucrPlayerExtSetSync = playerExtType.GetMethod(
                    "SetCustomRoleSync",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(Player), iCustomRoleType },
                    null);
                _ucrPlayerExtSet = playerExtType.GetMethod(
                    "SetCustomRole",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(Player), iCustomRoleType },
                    null);
                _ucrPlayerExtTryRemove = playerExtType.GetMethod(
                    "TryRemoveCustomRole",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(Player), typeof(bool) },
                    null);
            }
        }

        private static void EnsureExiledResolved()
        {
            if (_exiledSearched || _exiledExtGetCustomRoles != null)
                return;

            Assembly exApiAsm = FindLoadedAssembly("Exiled.API");
            Assembly exCrAsm = FindLoadedAssembly("Exiled.CustomRoles");
            if (exApiAsm == null || exCrAsm == null)
            {
                _exiledSearched = true;
                return;
            }

            _exiledSearched = true;
            Type exPlayerType = exApiAsm.GetType("Exiled.API.Features.Player", false);
            Type exCrExtType = exCrAsm.GetType("Exiled.CustomRoles.API.Extensions", false);
            Type exCrType = exCrAsm.GetType("Exiled.CustomRoles.API.Features.CustomRole", false);

            if (exPlayerType != null)
            {
                _exiledPlayerGetHub = exPlayerType.GetMethod(
                    "Get",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(ReferenceHub) },
                    null);
                _exiledPlayerGetLabApi = exPlayerType.GetMethod(
                    "Get",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(Player) },
                    null);

                if (exCrExtType != null)
                {
                    _exiledExtGetCustomRoles = exCrExtType.GetMethod(
                        "GetCustomRoles",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new Type[] { exPlayerType },
                        null);
                }

                if (exCrType != null)
                {
                    _exiledCustomRoleName = exCrType.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance);
                    _exiledCustomRoleAdd = exCrType.GetMethod(
                        "AddRole",
                        BindingFlags.Public | BindingFlags.Instance,
                        null,
                        new Type[] { exPlayerType },
                        null);
                    _exiledCustomRoleRemove = exCrType.GetMethod(
                        "RemoveRole",
                        BindingFlags.Public | BindingFlags.Instance,
                        null,
                        new Type[] { exPlayerType },
                        null);
                }

                _exiledItemGetSerial = null;
                Type exItemType = exApiAsm.GetType("Exiled.API.Features.Items.Item", false);
                if (exItemType != null)
                {
                    MethodInfo[] itemGets = exItemType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                    for (int i = 0; i < itemGets.Length; i++)
                    {
                        MethodInfo m = itemGets[i];
                        if (m.Name == "Get" && !m.IsGenericMethodDefinition)
                        {
                            ParameterInfo[] ps = m.GetParameters();
                            if (ps.Length == 1 && ps[0].ParameterType == typeof(ushort))
                            {
                                _exiledItemGetSerial = m;
                                break;
                            }
                        }
                    }
                }

                Assembly exCiAsm = FindLoadedAssembly("Exiled.CustomItems");
                if (exCiAsm != null && exItemType != null)
                {
                    Type exCiType = exCiAsm.GetType("Exiled.CustomItems.API.Features.CustomItem", false);
                    if (exCiType != null)
                    {
                        MethodInfo[] tryGets = exCiType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                        for (int i = 0; i < tryGets.Length; i++)
                        {
                            MethodInfo m = tryGets[i];
                            if (m.Name == "TryGet")
                            {
                                ParameterInfo[] ps = m.GetParameters();
                                if (ps.Length == 2 && ps[0].ParameterType == exItemType && ps[1].IsOut)
                                {
                                    _exiledCustomItemTryGet = m;
                                    break;
                                }
                            }
                        }

                        _exiledCustomItemGive = exCiType.GetMethod(
                            "Give",
                            BindingFlags.Public | BindingFlags.Instance,
                            null,
                            new Type[] { exPlayerType, typeof(bool) },
                            null);
                    }
                }
            }
        }

        private static object GetUcrSummoned(Player player)
        {
            if (player == null)
                return null;
            EnsureUcrResolved();
            if (_ucrSummonedType == null)
                return null;

            object summoned = null;
            if (_ucrSummonedGetPlayer != null)
                summoned = _ucrSummonedGetPlayer.Invoke(null, new object[] { player });
            else if (_ucrSummonedGetHub != null && player.ReferenceHub != null)
                summoned = _ucrSummonedGetHub.Invoke(null, new object[] { player.ReferenceHub });

            if (summoned == null)
                return null;

            if (_ucrSummonedIsValid != null)
            {
                object validObj = _ucrSummonedIsValid.GetValue(summoned, null);
                if (validObj is bool && !(bool)validObj)
                    return null;
            }
            return summoned;
        }

        private static object GetExiledPlayer(Player player)
        {
            if (player == null)
                return null;
            EnsureExiledResolved();
            if (_exiledPlayerGetHub != null && player.ReferenceHub != null)
                return _exiledPlayerGetHub.Invoke(null, new object[] { player.ReferenceHub });
            if (_exiledPlayerGetLabApi != null)
                return _exiledPlayerGetLabApi.Invoke(null, new object[] { player });
            return null;
        }

        public static bool HasCustomRole(Player player)
        {
            if (player == null || player.IsDestroyed)
                return false;

            try
            {
                object summoned = GetUcrSummoned(player);
                if (summoned != null && _ucrSummonedRoleProp != null)
                {
                    if (_ucrSummonedRoleProp.GetValue(summoned, null) != null)
                        return true;
                }
            }
            catch
            {
                // Ignore soft-reflection probe errors.
            }

            try
            {
                object exPlayer = GetExiledPlayer(player);
                if (exPlayer != null && _exiledExtGetCustomRoles != null)
                {
                    IEnumerable roles = _exiledExtGetCustomRoles.Invoke(null, new object[] { exPlayer }) as IEnumerable;
                    if (roles != null)
                    {
                        foreach (object role in roles)
                        {
                            if (role != null)
                                return true;
                        }
                    }
                }
            }
            catch
            {
                // Ignore soft-reflection probe errors.
            }

            return false;
        }

        public static CustomRoleSnapshot Capture(Player player, Action<string> logDebug)
        {
            CustomRoleSnapshot snap = new CustomRoleSnapshot();
            if (player == null || player.IsDestroyed)
                return snap;

            try
            {
                object summoned = GetUcrSummoned(player);
                if (summoned != null && _ucrSummonedRoleProp != null)
                {
                    object roleObj = _ucrSummonedRoleProp.GetValue(summoned, null);
                    if (roleObj != null)
                    {
                        snap.UcrSummoned = summoned;
                        snap.UcrRole = roleObj;
                        if (_ucrICustomRoleName != null)
                            snap.DisplayName = _ucrICustomRoleName.GetValue(roleObj, null) as string;
                        if (logDebug != null)
                            logDebug(string.Format("Captured UCR custom role '{0}' from {1}", snap.DisplayName ?? roleObj.ToString(), player.Nickname));
                    }
                }
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("UCR custom role capture error: " + ex.Message);
            }

            try
            {
                object exPlayer = GetExiledPlayer(player);
                if (exPlayer != null && _exiledExtGetCustomRoles != null)
                {
                    IEnumerable roles = _exiledExtGetCustomRoles.Invoke(null, new object[] { exPlayer }) as IEnumerable;
                    if (roles != null)
                    {
                        foreach (object role in roles)
                        {
                            if (role == null)
                                continue;
                            snap.ExiledRoles.Add(role);
                            if (string.IsNullOrEmpty(snap.DisplayName) && _exiledCustomRoleName != null)
                                snap.DisplayName = _exiledCustomRoleName.GetValue(role, null) as string;
                        }
                        if (snap.ExiledRoles.Count > 0 && logDebug != null)
                            logDebug(string.Format("Captured {0} EXILED custom role(s) ('{1}') from {2}", snap.ExiledRoles.Count, snap.DisplayName ?? "CustomRole", player.Nickname));
                    }
                }
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("Exiled.CustomRoles capture error: " + ex.Message);
            }

            return snap;
        }

        public static bool IsAutoEventRunning()
        {
            try
            {
                if (_autoEventCurrentProp == null)
                {
                    if (_autoEventSearched)
                        return false;
                    _autoEventSearched = true;

                    Assembly aeAsm = FindLoadedAssembly("AutoEvent");
                    if (aeAsm == null)
                        return false;
                    Type emType = aeAsm.GetType("AutoEvent.API.EventManager", false)
                        ?? aeAsm.GetType("AutoEvent.Loader.EventManager", false);
                    if (emType == null)
                        return false;
                    _autoEventCurrentProp = emType.GetProperty("CurrentEvent", BindingFlags.Public | BindingFlags.Static);
                    if (_autoEventCurrentProp == null)
                        return false;
                }
                return _autoEventCurrentProp.GetValue(null, null) != null;
            }
            catch
            {
                return false;
            }
        }

        public static object TryCaptureExiledCustomItem(ushort serial, Action<string> logDebug)
        {
            if (serial == 0)
                return null;
            try
            {
                EnsureExiledResolved();
                if (_exiledItemGetSerial == null || _exiledCustomItemTryGet == null)
                    return null;
                object exItem = _exiledItemGetSerial.Invoke(null, new object[] { serial });
                if (exItem == null)
                    return null;
                object[] args = new object[] { exItem, null };
                object found = _exiledCustomItemTryGet.Invoke(null, args);
                if (found is bool && (bool)found && args[1] != null)
                    return args[1];
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("Exiled.CustomItems capture warning: " + ex.Message);
            }
            return null;
        }

        public static bool TryGiveExiledCustomItem(Player replacement, object customItem, Action<string> logDebug)
        {
            if (replacement == null || replacement.IsDestroyed || customItem == null)
                return false;
            try
            {
                EnsureExiledResolved();
                if (_exiledCustomItemGive == null)
                    return false;
                object exRep = GetExiledPlayer(replacement);
                if (exRep == null)
                    return false;
                _exiledCustomItemGive.Invoke(customItem, new object[] { exRep, false });
                return true;
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("Exiled.CustomItems give warning: " + ex.Message);
                return false;
            }
        }

        public static void DetachUcrFromPlayer(Player player, CustomRoleSnapshot snap, Action<string> logDebug)
        {
            if (player == null || player.IsDestroyed || snap == null || snap.UcrRole == null)
                return;

            try
            {
                bool removed = false;
                if (_ucrPlayerExtTryRemove != null)
                {
                    object res = _ucrPlayerExtTryRemove.Invoke(null, new object[] { player, false });
                    removed = res is bool && (bool)res;
                }
                if (!removed && snap.UcrSummoned != null && _ucrSummonedRemove != null)
                {
                    _ucrSummonedRemove.Invoke(snap.UcrSummoned, null);
                }
                if (logDebug != null)
                    logDebug("Detached UCR custom role from AFK player " + player.Nickname);
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("Failed to detach UCR custom role: " + ex.Message);
            }
        }

        public static void DetachExiledFromPlayer(Player player, CustomRoleSnapshot snap, Action<string> logDebug)
        {
            if (player == null || player.IsDestroyed || snap == null || snap.ExiledRoles == null || snap.ExiledRoles.Count == 0)
                return;

            try
            {
                EnsureExiledResolved();
                if (_exiledCustomRoleRemove != null)
                {
                    object exPlayer = GetExiledPlayer(player);
                    if (exPlayer != null)
                    {
                        for (int i = 0; i < snap.ExiledRoles.Count; i++)
                        {
                            object role = snap.ExiledRoles[i];
                            if (role != null)
                                _exiledCustomRoleRemove.Invoke(role, new object[] { exPlayer });
                        }
                        if (logDebug != null)
                            logDebug("Detached EXILED custom role(s) from AFK player " + player.Nickname);
                    }
                }
            }
            catch (Exception ex)
            {
                if (logDebug != null)
                    logDebug("Failed to detach EXILED custom role: " + ex.Message);
            }
        }

        public static void DetachFromPlayer(Player player, CustomRoleSnapshot snap, Action<string> logDebug)
        {
            if (player == null || player.IsDestroyed || snap == null || !snap.HasAny)
                return;

            DetachUcrFromPlayer(player, snap, logDebug);
            DetachExiledFromPlayer(player, snap, logDebug);

            // Keep static searched flags referenced to avoid unused field warnings.
            if (!_ucrSearched && !_exiledSearched)
                return;
        }

        public static bool ApplyToReplacement(Player replacement, CustomRoleSnapshot snap, Action<string> logDebug)
        {
            if (replacement == null || replacement.IsDestroyed || snap == null || !snap.HasAny)
                return false;

            bool anyApplied = false;

            if (snap.UcrRole != null)
            {
                try
                {
                    EnsureUcrResolved();
                    if (_ucrPlayerExtSetSync != null)
                    {
                        object summoned = _ucrPlayerExtSetSync.Invoke(null, new object[] { replacement, snap.UcrRole });
                        anyApplied = summoned != null;
                    }
                    else if (_ucrSummonedSummon != null)
                    {
                        object summoned = _ucrSummonedSummon.Invoke(null, new object[] { replacement, snap.UcrRole });
                        anyApplied = summoned != null;
                    }
                    else if (_ucrPlayerExtSet != null)
                    {
                        _ucrPlayerExtSet.Invoke(null, new object[] { replacement, snap.UcrRole });
                        anyApplied = true;
                    }

                    if (anyApplied && logDebug != null)
                        logDebug(string.Format("Applied UCR custom role '{0}' to replacement {1}", snap.DisplayName ?? "CustomRole", replacement.Nickname));
                }
                catch (Exception ex)
                {
                    if (logDebug != null)
                        logDebug("Failed to apply UCR custom role to replacement: " + ex.Message);
                }
            }

            if (snap.ExiledRoles != null && snap.ExiledRoles.Count > 0)
            {
                try
                {
                    EnsureExiledResolved();
                    object exRep = GetExiledPlayer(replacement);
                    if (exRep != null && _exiledCustomRoleAdd != null)
                    {
                        for (int i = 0; i < snap.ExiledRoles.Count; i++)
                        {
                            object role = snap.ExiledRoles[i];
                            if (role == null)
                                continue;
                            _exiledCustomRoleAdd.Invoke(role, new object[] { exRep });
                            anyApplied = true;
                        }
                        if (anyApplied && logDebug != null)
                            logDebug(string.Format("Applied EXILED custom role '{0}' to replacement {1}", snap.DisplayName ?? "CustomRole", replacement.Nickname));
                    }
                }
                catch (Exception ex)
                {
                    if (logDebug != null)
                        logDebug("Failed to apply EXILED custom role to replacement: " + ex.Message);
                }
            }

            return anyApplied;
        }
    }
}
