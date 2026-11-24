using UnityEngine;

namespace HisaCat.UndoRedoText.Utility
{
    /// <summary>
    /// Unity의 레거시 입력 API로 수정자 키의 상태와 종류를 판별한다.<br/>
    /// RimWorld 1.6 이하에서는 IMGUI 이벤트의 수정자 정보만으로 실제 키 상태를
    /// 판별하지 못하는 경우가 있어 <see cref="Input.GetKey(KeyCode)"/>로 보완한다.
    /// </summary>
    internal static class InputUtility
    {
        public static bool IsLeftCtrlOrCmdHeld()
            => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.LeftCommand);

        public static bool IsRightCtrlOrCmdHeld()
            => Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.RightCommand);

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
    }
}
