using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HisaCat.UndoRedoText.Utility
{
    /// <summary>
    /// Unity 입력 API로 수정자 키와 단축키 대상 키 상태를 읽는다.<br/>
    /// IMGUI <see cref="Event"/>만으로는 수정자/본키가 비는 경우가 있어
    /// <see cref="Input.GetKey(KeyCode)"/>로 보완한다.<br/>
    /// RimWorld 1.7에서는 텍스트 포커스 중 <see cref="Input.GetKeyDown"/>이
    /// <c>TextFocus</c>에 가려 Z/Y/Home/End 등이 거짓이 된다.
    /// 수정자(Ctrl/Shift/Alt)는 가려지지 않고, 본키는 비공개 <c>GetKeyDownRaw</c>로 읽는다.
    /// </summary>
    internal static class InputUtility
    {
#if RIMWORLD_1_7_OR_NEWER
        private static readonly Func<KeyCode, bool> getKeyDownRaw = BindKeyDownRaw();

        private static Func<KeyCode, bool> BindKeyDownRaw()
        {
            MethodInfo method = AccessTools.Method(typeof(Input), "GetKeyDownRaw", new[] { typeof(KeyCode) });
            if (method == null)
                return null;

            try
            {
                return (Func<KeyCode, bool>)Delegate.CreateDelegate(typeof(Func<KeyCode, bool>), method);
            }
            catch
            {
                return key => (bool)method.Invoke(null, new object[] { key });
            }
        }
#endif

        public static bool IsLeftCtrlOrCmdHeld()
            => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.LeftCommand);

        public static bool IsRightCtrlOrCmdHeld()
            => Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.RightCommand);

        public static bool IsCtrlOrCmdHeld()
            => IsLeftCtrlOrCmdHeld() || IsRightCtrlOrCmdHeld();

        public static bool IsShiftHeld()
            => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        public static bool IsAltHeld()
            => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

        public static bool IsCtrlOrCmdKey(KeyCode key)
            => IsLeftCtrlOrCmdKey(key) || IsRightCtrlOrCmdKey(key);

        public static bool IsLeftCtrlOrCmdKey(KeyCode key)
            => key == KeyCode.LeftControl || key == KeyCode.LeftCommand;

        public static bool IsRightCtrlOrCmdKey(KeyCode key)
            => key == KeyCode.RightControl || key == KeyCode.RightCommand;

        /// <summary>
        /// 텍스트 포커스에 가려지지 않은 KeyDown인지 확인한다.
        /// 1.7은 <c>GetKeyDownRaw</c>, 그 외/바인딩 실패 시 <see cref="Input.GetKeyDown"/>을 쓴다.
        /// </summary>
        public static bool WasKeyPressed(KeyCode key)
        {
#if RIMWORLD_1_7_OR_NEWER
            if (getKeyDownRaw != null)
                return getKeyDownRaw(key);
#endif
            return Input.GetKeyDown(key);
        }
    }
}
