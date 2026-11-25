using HisaCat.UndoRedoText.Settings;
using HisaCat.UndoRedoText.Utility;
using UnityEngine;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>텍스트 입력 기록에 적용할 명령.</summary>
    internal enum TextCommand
    {
        Undo,
        Redo,
    }

    /// <summary>
    /// 실행 취소와 다시 실행 단축키를 판별하고 텍스트 입력란에 전달한다.<br/>
    /// <see cref="OnGUIScope.Begin"/>이 <see cref="Arm"/>으로 명령을 예약하고,
    /// <see cref="TextFieldScope.Begin"/>이 <see cref="TryClaim"/>과 <see cref="TextHistory.TryApply"/>를 통해
    /// 해당 컨트롤 ID의 기록에 명령을 적용한다. 예약된 ID가 일치하면 Unity가 아직 포커스를
    /// 설정하지 않은 입력란도 명령을 가져갈 수 있다.<br/>
    /// 소비한 키는 <see cref="Patch.Patch_KeyBindingDef_JustPressed"/>가 같은 프레임의
    /// <see cref="Verse.KeyBindingDef.JustPressed"/>도 막을 수 있도록 별도로 기억한다.
    /// 문서 맨앞/맨끝 이동은 <see cref="TextNavigation"/>이 처리하며,
    /// 프레임 점유와 소비 키 기억은 이 클래스의 API를 공유한다.
    /// </summary>
    internal static class TextShortcut
    {
        /// <summary>Ctrl+Z가 KeyCode 없이 들어올 때의 문자. ASCII SUB, 0x1A.</summary>
        private const char CtrlUndo = '\u001a';

        /// <summary>Ctrl+Y가 KeyCode 없이 들어올 때의 문자. ASCII EM, 0x19.</summary>
        private const char CtrlRedo = '\u0019';

        /// <summary>현재 <see cref="Verse.Root.OnGUI"/> 호출에서 적용을 기다리는 명령이 있는지 나타낸다.</summary>
        private static bool armed;

        /// <summary><see cref="Arm"/>이 예약하고 <see cref="TryClaim"/>이 대조할 IMGUI 컨트롤 ID.</summary>
        private static int armedId;

        /// <summary><see cref="Arm"/>이 예약하고 <see cref="TryClaim"/>이 반환할 Undo 또는 Redo 명령.</summary>
        private static TextCommand armedCommand;

        /// <summary>
        /// <see cref="Arm"/> 또는 <see cref="TryClaim"/>의 직접 판별 경로가 명령을 처리한 프레임.<br/>
        /// 현재 프레임과 같으면 다른 입력란이나 다른 <see cref="Verse.Root.OnGUI"/> 호출에서 중복 적용하지 않는다.
        /// 문서 이동 단축키(<see cref="TextNavigation"/>)도 같은 프레임 점유를 공유한다.
        /// </summary>
        private static int commandFrame = -1;

        /// <summary>이번 프레임에 Undo/Redo 또는 문서 이동 단축키가 이미 처리되었는지 나타낸다.</summary>
        public static bool IsFrameOccupied => commandFrame == Time.frameCount;

        /// <summary>
        /// 이번 프레임의 단축키 처리 슬롯을 점유한다.
        /// 이미 점유되었으면 <see langword="false"/>를 반환한다.
        /// </summary>
        public static bool TryOccupyFrame()
        {
            if (commandFrame == Time.frameCount)
                return false;

            commandFrame = Time.frameCount;
            return true;
        }

        /// <summary>
        /// 텍스트 입력란 단축키가 소비한 키를 이번 프레임 동안 기억한다.
        /// <paramref name="key"/>가 없으면 <paramref name="fallback"/>을 사용한다.
        /// </summary>
        public static void RememberConsumedKey(KeyCode key, KeyCode fallback = KeyCode.None)
        {
            if (key == KeyCode.None)
                key = fallback;
            consumedKey = key;
            consumedFrame = Time.frameCount;
        }

        /// <summary>텍스트 입력란이 실행 취소 또는 다시 실행 단축키로 소비한 키.</summary>
        private static KeyCode consumedKey = KeyCode.None;

        /// <summary><see cref="consumedKey"/>가 유효한 프레임.</summary>
        private static int consumedFrame = -1;

        /// <summary>
        /// 지정한 키가 이번 프레임에 텍스트 입력란의 단축키로 소비되었는지 확인한다.
        /// <see cref="Patch.Patch_KeyBindingDef_JustPressed"/>가 <see cref="Verse.KeyBindingDef.JustPressed"/>의
        /// 결과를 거짓으로 바꾸어 같은 키의 인게임 단축키를 함께 막을 때 사용한다.
        /// </summary>
        public static bool ConsumedKey(KeyCode key)
            => consumedFrame == Time.frameCount && key != KeyCode.None && key == consumedKey;

        /// <summary>
        /// 현재 <see cref="Verse.Root.OnGUI"/> 호출에 예약된 명령을 취소한다.<br/>
        /// <see cref="OnGUIScope.Begin"/>은 이전 호출의 잔여 상태를, <see cref="OnGUIScope.End"/>는
        /// 현재 호출의 미회수 상태를 지운다. 프레임 단위인 <see cref="commandFrame"/>과 소비 키는 유지한다.
        /// </summary>
        public static void ClearArm() => armed = false;

        /// <summary>지정한 입력란에 예약된 명령이 있으면 취소한다.</summary>
        public static void Disarm(int id)
        {
            if (armed && armedId == id)
                armed = false;
        }

        /// <summary>
        /// <see cref="Verse.Root.OnGUI"/> Prefix에서 추적 중인 입력란 ID에 적용할 명령을 예약한다.<br/>
        /// KeyDown 이벤트는 <see cref="Event.Use"/>로 소비하고 <see cref="Remember"/>로 키를 남겨,
        /// <see cref="Patch.Patch_KeyBindingDef_JustPressed"/>도 같은 프레임의 게임 키 바인딩을 차단하게 한다.<br/>
        /// 같은 프레임에 명령이 이미 예약되었어도 이벤트 소비 상태는 갱신하지만,
        /// 텍스트 기록에 적용할 명령은 중복으로 예약하지 않는다.
        /// </summary>
        public static void Arm(Event current, int id, TextCommand command)
        {
            Remember(current, command);
            if (current.type == EventType.KeyDown)
                current.Use();
            if (TryOccupyFrame() == false)
                return;

            armed = true;
            armedId = id;
            armedCommand = command;
        }

        /// <summary>
        /// 예약된 명령이 있고 입력란이 포커스되었거나 컨트롤 ID가 <see cref="armedId"/>와 같으면
        /// 예약을 해제하고 명령을 반환한다.<br/>
        /// 예약이 없으면 포커스된 입력란이고 이번 프레임에 아직 명령을 처리하지 않았을 때만
        /// <see cref="TryMatch"/>로 현재 이벤트를 직접 판별한다.
        /// 두 경로 모두 성공하면 <see cref="ConsumeEvent"/>로 KeyDown 이벤트를 소비한다.
        /// </summary>
        public static bool TryClaim(int id, bool focused, out TextCommand command)
        {
            command = armedCommand;
            bool apply = false;
            if (armed && (focused || id == armedId))
            {
                armed = false;
                apply = true;
            }
            else if (armed == false
                && focused
                && IsFrameOccupied == false
                && TryMatch(Event.current, out command))
            {
                if (TryOccupyFrame() == false)
                    return false;

                Remember(Event.current, command);
                apply = true;
            }

            if (apply)
                ConsumeEvent();
            return apply;
        }

        /// <summary>
        /// 현재 이벤트가 설정에서 활성화된 Ctrl+Z, Ctrl+Shift+Z 또는 Ctrl+Y인지 판별한다.
        /// Alt가 함께 눌린 조합은 단축키로 처리하지 않는다.
        /// </summary>
        public static bool TryMatch(Event current, out TextCommand command)
        {
            command = default;
            if (!IsKeyDown(current) || AltHeld(current) || !CtrlHeld(current))
                return false;

            bool shift = ShiftHeld(current);
            KeyCode key = ShortcutKey(current);
            if (key == KeyCode.None)
                return false;

            UndoRedoTextSettings settings = UndoRedoTextSettings.Instance;
            if (key == KeyCode.Z && shift)
            {
                if (!settings.EnableRedoShift)
                    return false;
                command = TextCommand.Redo;
                return true;
            }

            if (key == KeyCode.Z)
            {
                if (!settings.EnableUndo)
                    return false;
                command = TextCommand.Undo;
                return true;
            }

            if (key == KeyCode.Y && !shift)
            {
                if (!settings.EnableRedo)
                    return false;
                command = TextCommand.Redo;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 소비한 키를 이번 프레임 동안 기억한다.
        /// <see cref="Event.keyCode"/>가 없으면 제어 문자와 명령 종류로 Z 또는 Y를 판별한다.
        /// Ctrl+Shift+Z도 Z로 기록하여 해당 키에 지정된 게임 기능을 함께 차단한다.
        /// </summary>
        private static void Remember(Event current, TextCommand command)
        {
            KeyCode key = (current?.keyCode) ?? KeyCode.None;
            if (key == KeyCode.None)
                key = command == TextCommand.Redo && current?.character == CtrlRedo ? KeyCode.Y : KeyCode.Z;
            consumedKey = key;
            consumedFrame = Time.frameCount;
        }

        /// <summary>
        /// 현재 키 입력 이벤트를 소비한다.
        /// 이미 <see cref="Event.Use()"/>가 호출되어 type이 Used로 바뀐 경우에도 rawType이 KeyDown이면 처리한다.
        /// </summary>
        private static void ConsumeEvent()
        {
            Event current = Event.current;
            if (current == null)
                return;
            if (current.type == EventType.KeyDown || current.rawType == EventType.KeyDown)
                current.Use();
        }

        /// <summary>이벤트가 아직 소비되지 않았거나 이미 소비된 KeyDown인지 확인한다.</summary>
        private static bool IsKeyDown(Event current)
        {
            if (current == null)
                return false;

            return current.type == EventType.KeyDown || current.rawType == EventType.KeyDown;
        }

        /// <summary>
        /// Ctrl 또는 Command 수정자가 눌렸는지 확인한다.
        /// 수정자 정보 없이 <see cref="CtrlUndo"/> 또는 <see cref="CtrlRedo"/> 제어 문자만 있는 이벤트도 포함한다.<br/>
        /// RimWorld 1.6 이하에서는 IMGUI 이벤트 정보가 빠질 수 있어 실제 키 상태도 함께 확인한다.
        /// </summary>
        private static bool CtrlHeld(Event current)
        {
#if RIMWORLD_1_7_OR_NEWER
            if (current.control || current.command)
                return true;

            return current.character == CtrlUndo || current.character == CtrlRedo;
#else
            if (InputUtility.IsLeftCtrlOrCmdHeld() || InputUtility.IsRightCtrlOrCmdHeld())
                return true;

            if (current.control || current.command)
                return true;

            return current.character == CtrlUndo || current.character == CtrlRedo;
#endif
        }

        /// <summary>
        /// Shift 수정자가 눌렸는지 확인한다.
        /// RimWorld 1.6 이하에서는 IMGUI 이벤트에서 빠질 수 있어 레거시 입력 상태도 함께 확인한다.
        /// </summary>
        private static bool ShiftHeld(Event current)
        {
#if RIMWORLD_1_7_OR_NEWER
            return current.shift;
#else
            if (InputUtility.IsShiftHeld()) return true;

            return current.shift;
#endif
        }

#pragma warning disable RCS1163
        /// <summary>
        /// Alt 수정자가 눌렸는지 확인한다.
        /// RimWorld 1.6 이하에서는 레거시 입력 상태를 사용한다.
        /// </summary>
        private static bool AltHeld(Event current)
        {
#if RIMWORLD_1_7_OR_NEWER
            return current.alt;
#else
            return InputUtility.IsAltHeld();
#endif
        }
#pragma warning restore RCS1163

        /// <summary>
        /// 실행 취소 또는 다시 실행 단축키에 해당하는 <see cref="KeyCode"/>를 구한다.
        /// keyCode가 없으면 제어 문자나 문자 값으로 Z 또는 Y를 판별한다.<br/>
        /// RimWorld 1.6 이하에서 keyCode가 Ctrl/Command 키 자체로 보고된 경우에는
        /// 실제로 눌린 Z 또는 Y 키를 확인하여 보완한다.
        /// </summary>
        private static KeyCode ShortcutKey(Event current)
        {
            KeyCode key = current.keyCode;
            if (key == KeyCode.None)
            {
                char character = current.character;
                if (character == CtrlUndo || character == 'z' || character == 'Z')
                    return KeyCode.Z;
                if (character == CtrlRedo || character == 'y' || character == 'Y')
                    return KeyCode.Y;
            }

#if RIMWORLD_1_7_OR_NEWER
            return key;
#else
            if (key == KeyCode.None || InputUtility.IsCtrlOrCmdKey(key))
            {
                if (Input.GetKeyDown(KeyCode.Z))
                    return KeyCode.Z;
                if (Input.GetKeyDown(KeyCode.Y))
                    return KeyCode.Y;
            }

            return key;
#endif
        }
    }
}
