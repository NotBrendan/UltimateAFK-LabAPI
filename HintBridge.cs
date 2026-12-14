using System;
using System.Collections.Generic;
using System.Reflection;
using LabApi.Features.Wrappers;
using MEC;
using LabLogger = LabApi.Features.Console.Logger;

namespace UltimateAFK
{
    /// <summary>
    /// Soft-reflection HintServiceMeow bridge supporting both HintServiceMeow-LabAPI
    /// and HintServiceMeow-Exiled with automatic fallback to LabAPI native hints.
    /// </summary>
    internal sealed class HintBridge
    {
        private const string GraceHintId = "UltimateAFK.Grace";
        private const string NoticeHintId = "UltimateAFK.Notice";

        private bool _resolved;
        private bool _hsmAvailable;
        private MethodInfo _pdGetMethod;
        private MethodInfo _pdAddHintMethod;
        private MethodInfo _pdGetHintMethod;
        private MethodInfo _pdRemoveHintMethod;
        private Type _hintType;
        private PropertyInfo _propId;
        private PropertyInfo _propText;
        private PropertyInfo _propFontSize;
        private PropertyInfo _propYCoord;
        private PropertyInfo _propAlignment;
        private PropertyInfo _propHide;
        private object _centerAlignValue;

        private readonly HashSet<int> _hsmGraceActive = new HashSet<int>();
        private readonly HashSet<int> _nativeGraceActive = new HashSet<int>();
        private readonly Dictionary<int, CoroutineHandle> _noticeTimers = new Dictionary<int, CoroutineHandle>();

        public void ResetProbe()
        {
            if (!_hsmAvailable)
                _resolved = false;
        }

        private void EnsureResolved()
        {
            if (_resolved)
                return;
            _resolved = true;

            try
            {
                Assembly hsmAsm = null;
                Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    Assembly asm = loaded[i];
                    if (asm == null)
                        continue;
                    AssemblyName an = asm.GetName();
                    string name = an != null ? an.Name : null;
                    if (name != null && name.IndexOf("HintServiceMeow", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (asm.GetType("HintServiceMeow.Core.Utilities.PlayerDisplay", false) != null)
                        {
                            hsmAsm = asm;
                            break;
                        }
                    }
                }

                if (hsmAsm == null)
                    return;

                Type pdType = hsmAsm.GetType("HintServiceMeow.Core.Utilities.PlayerDisplay", false);
                Type hintType = hsmAsm.GetType("HintServiceMeow.Core.Models.Hints.Hint", false);
                Type abstractHintType = hsmAsm.GetType("HintServiceMeow.Core.Models.Hints.AbstractHint", false);
                Type alignType = hsmAsm.GetType("HintServiceMeow.Core.Enum.HintAlignment", false);
                if (pdType == null || hintType == null || abstractHintType == null || alignType == null)
                    return;

                MethodInfo getMethod = pdType.GetMethod(
                    "Get",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(ReferenceHub) },
                    null);
                MethodInfo addMethod = pdType.GetMethod(
                    "AddHint",
                    BindingFlags.Public | BindingFlags.Instance,
                    null,
                    new Type[] { abstractHintType },
                    null);
                MethodInfo getHintMethod = pdType.GetMethod(
                    "GetHint",
                    BindingFlags.Public | BindingFlags.Instance,
                    null,
                    new Type[] { typeof(string) },
                    null);
                MethodInfo removeHintMethod = pdType.GetMethod(
                    "RemoveHint",
                    BindingFlags.Public | BindingFlags.Instance,
                    null,
                    new Type[] { typeof(string) },
                    null);

                if (getMethod == null || addMethod == null || getHintMethod == null)
                    return;

                PropertyInfo pId = hintType.GetProperty("Id");
                PropertyInfo pText = hintType.GetProperty("Text");
                PropertyInfo pFont = hintType.GetProperty("FontSize");
                PropertyInfo pY = hintType.GetProperty("YCoordinate");
                PropertyInfo pAlign = hintType.GetProperty("Alignment");
                PropertyInfo pHide = hintType.GetProperty("Hide");
                if (pId == null || pText == null || pHide == null)
                    return;

                _pdGetMethod = getMethod;
                _pdAddHintMethod = addMethod;
                _pdGetHintMethod = getHintMethod;
                _pdRemoveHintMethod = removeHintMethod;
                _hintType = hintType;
                _propId = pId;
                _propText = pText;
                _propFontSize = pFont;
                _propYCoord = pY;
                _propAlignment = pAlign;
                _propHide = pHide;
                _centerAlignValue = Enum.Parse(alignType, "Center");
                _hsmAvailable = true;
            }
            catch (Exception ex)
            {
                _hsmAvailable = false;
                LabLogger.Warn("[UltimateAFK] HintServiceMeow bridge unavailable, falling back to LabAPI hints: " + ex.Message);
            }
        }

        public void ShowPersistent(Player player, string text)
        {
            if (player == null || player.IsDestroyed || !player.IsReady)
                return;

            int pid = player.PlayerId;
            EnsureResolved();
            if (_hsmAvailable && TrySetHsmHint(player, GraceHintId, text, 24, 300f))
            {
                _nativeGraceActive.Remove(pid);
                _hsmGraceActive.Add(pid);
                return;
            }

            _nativeGraceActive.Add(pid);
            player.SendHint(text, 1.3f);
        }

        public void ClearPersistent(Player player)
        {
            if (player == null || player.IsDestroyed)
                return;

            int pid = player.PlayerId;
            if (_hsmGraceActive.Remove(pid) && _hsmAvailable)
                TryClearHsmHint(player, GraceHintId);

            if (_nativeGraceActive.Remove(pid) && player.IsReady)
                player.SendHint(string.Empty, 0.1f);
        }

        public void ShowNotice(Player player, string text, float duration)
        {
            if (player == null || player.IsDestroyed || !player.IsReady)
                return;

            int pid = player.PlayerId;
            KillNoticeTimer(pid);

            EnsureResolved();
            if (_hsmAvailable && TrySetHsmHint(player, NoticeHintId, text, 24, 260f))
            {
                _noticeTimers[pid] = Timing.CallDelayed(Math.Max(0.5f, duration), delegate
                {
                    _noticeTimers.Remove(pid);
                    Player target = Player.Get(pid);
                    if (target != null && !target.IsDestroyed)
                        TryClearHsmHint(target, NoticeHintId);
                });
                return;
            }

            player.SendHint(text, duration);
        }

        public void ClearTracked(int playerId)
        {
            _hsmGraceActive.Remove(playerId);
            _nativeGraceActive.Remove(playerId);
            KillNoticeTimer(playerId);
        }

        public void ResetAll()
        {
            _hsmGraceActive.Clear();
            _nativeGraceActive.Clear();
            List<CoroutineHandle> handles = new List<CoroutineHandle>(_noticeTimers.Values);
            for (int i = 0; i < handles.Count; i++)
            {
                if (handles[i].IsRunning)
                    Timing.KillCoroutines(handles[i]);
            }
            _noticeTimers.Clear();
        }

        private void KillNoticeTimer(int playerId)
        {
            CoroutineHandle handle;
            if (_noticeTimers.TryGetValue(playerId, out handle))
            {
                if (handle.IsRunning)
                    Timing.KillCoroutines(handle);
                _noticeTimers.Remove(playerId);
            }
        }

        private bool TrySetHsmHint(Player player, string hintId, string text, int fontSize, float yCoord)
        {
            try
            {
                ReferenceHub hub = player.ReferenceHub;
                if (hub == null)
                    return false;

                object display = _pdGetMethod.Invoke(null, new object[] { hub });
                if (display == null)
                    return false;

                object hint = _pdGetHintMethod.Invoke(display, new object[] { hintId });
                bool isNew = false;
                if (hint == null)
                {
                    hint = Activator.CreateInstance(_hintType);
                    _propId.SetValue(hint, hintId, null);
                    if (_propAlignment != null && _centerAlignValue != null)
                        _propAlignment.SetValue(hint, _centerAlignValue, null);
                    isNew = true;
                }

                if (_propFontSize != null)
                    _propFontSize.SetValue(hint, fontSize, null);
                if (_propYCoord != null)
                    _propYCoord.SetValue(hint, yCoord, null);
                _propText.SetValue(hint, text, null);
                _propHide.SetValue(hint, false, null);

                if (isNew)
                    _pdAddHintMethod.Invoke(display, new object[] { hint });

                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TryClearHsmHint(Player player, string hintId)
        {
            if (!_hsmAvailable || player == null || player.IsDestroyed)
                return;

            try
            {
                ReferenceHub hub = player.ReferenceHub;
                if (hub == null)
                    return;

                object display = _pdGetMethod.Invoke(null, new object[] { hub });
                if (display == null)
                    return;

                if (_pdRemoveHintMethod != null)
                {
                    _pdRemoveHintMethod.Invoke(display, new object[] { hintId });
                }
                else
                {
                    object hint = _pdGetHintMethod.Invoke(display, new object[] { hintId });
                    if (hint != null)
                        _propHide.SetValue(hint, true, null);
                }
            }
            catch
            {
                // Best effort cleanup on disconnect or role change.
            }
        }
    }
}
