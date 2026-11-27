using HisaCat.UndoRedoText.Settings;
using HisaCat.UndoRedoText.Utility;
using UnityEngine;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>텍스트 입력란의 문서 단위 커서/선택 이동 명령.</summary>
    internal enum TextNavCommand
    {
        /// <summary>문서 맨앞으로 커서를 옮기고 선택을 해제한다.</summary>
        DocumentStart,

        /// <summary>문서 맨뒤로 커서를 옮기고 선택을 해제한다.</summary>
        DocumentEnd,

        /// <summary>선택 기준점은 유지한 채 커서를 문서 맨앞으로 확장한다.</summary>
        SelectDocumentStart,

        /// <summary>선택 기준점은 유지한 채 커서를 문서 맨뒤로 확장한다.</summary>
        SelectDocumentEnd,
    }

    /// <summary>
    /// Ctrl/Command(+Shift)+Home/End로 문서 맨앞/맨끝 이동과 선택을 처리한다.<br/>
    /// RimWorld 1.4~1.6의 Unity <c>TextEditor</c>는 줄 단위 Home/End만 매핑하고
    /// 문서 단위 Ctrl(+Shift)+Home/End는 처리하지 않는다.
    /// 1.7에서도 이 모드가 같은 단축키를 소비해 게임 키 바인딩과 충돌하지 않게 한다.<br/>
    /// Undo/Redo와 달리 텍스트는 바꾸지 않고 커서/선택만 바꾸므로
    /// <see cref="TextHistory"/> 스택에 새 단계를 만들지 않는다.
    /// </summary>
    internal static class TextNavigation
    {
        /// <summary>현재 <see cref="Verse.Root.OnGUI"/> 호출에서 적용을 기다리는 이동 명령이 있는지 나타낸다.</summary>
        private static bool armed;

        /// <summary><see cref="Arm"/>이 예약하고 <see cref="TryClaim"/>이 대조할 IMGUI 컨트롤 ID.</summary>
        private static int armedId;

        /// <summary><see cref="Arm"/>이 예약하고 <see cref="TryClaim"/>이 반환할 이동 명령.</summary>
        private static TextNavCommand armedCommand;

        /// <summary>
        /// 현재 <see cref="Verse.Root.OnGUI"/> 호출에 예약된 이동 명령을 취소한다.<br/>
        /// <see cref="OnGUIScope.Begin"/>과 <see cref="OnGUIScope.End"/>에서 호출한다.
        /// </summary>
        public static void ClearArm() => armed = false;

        /// <summary>지정한 입력란에 예약된 이동 명령이 있으면 취소한다.</summary>
        public static void Disarm(int id)
        {
            if (armed && armedId == id)
                armed = false;
        }

        /// <summary>
        /// <see cref="Verse.Root.OnGUI"/> Prefix에서 추적 중인 입력란에 적용할 이동 명령을 예약한다.<br/>
        /// KeyDown 이벤트는 소비하고 Home/End 키를 기억하여 게임 키 바인딩도 함께 막는다.
        /// 같은 프레임에 Undo/Redo 또는 다른 이동이 이미 처리되었으면 중복 예약하지 않는다.
        /// </summary>
        public static void Arm(Event current, int id, TextNavCommand command)
        {
            Remember(current, command);
            if (current != null && current.type == EventType.KeyDown)
                current.Use();
            if (TextShortcut.TryOccupyFrame() == false)
                return;

            armed = true;
            armedId = id;
            armedCommand = command;
        }

        /// <summary>
        /// 예약된 이동 명령을 가져가거나, 포커스된 입력란에서 현재 이벤트를 직접 판별한다.<br/>
        /// 성공하면 KeyDown 이벤트를 소비하고 <see langword="true"/>를 반환한다.
        /// </summary>
        public static bool TryClaim(int id, bool focused, out TextNavCommand command)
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
                && TextShortcut.IsFrameOccupied == false
                && TryMatch(Event.current, out command))
            {
                if (TextShortcut.TryOccupyFrame() == false)
                    return false;

                Remember(Event.current, command);
                apply = true;
            }

            if (apply)
                ConsumeEvent();
            return apply;
        }

        /// <summary>
        /// 현재 이벤트가 설정에서 활성화된 Ctrl/Command(+Shift)+Home/End인지 판별한다.
        /// Alt가 함께 눌린 조합은 처리하지 않는다.
        /// </summary>
        public static bool TryMatch(Event current, out TextNavCommand command)
        {
            command = default;
            if (UndoRedoTextSettings.Instance.EnableCtrlHomeEnd == false)
                return false;
            if (IsKeyDown(current) == false || AltHeld(current) || CtrlHeld(current) == false)
                return false;

            KeyCode key = NavigationKey(current);
            if (key != KeyCode.Home && key != KeyCode.End)
                return false;

            bool shift = ShiftHeld(current);
            if (key == KeyCode.Home)
            {
                command = shift ? TextNavCommand.SelectDocumentStart : TextNavCommand.DocumentStart;
                return true;
            }

            command = shift ? TextNavCommand.SelectDocumentEnd : TextNavCommand.DocumentEnd;
            return true;
        }

        /// <summary>
        /// 이동 명령과 현재 텍스트/선택 기준으로 적용할 커서와 선택 기준점을 계산한다.<br/>
        /// 문서 이동은 선택을 해제하고, Shift 확장은 기존 <paramref name="select"/>를 기준점으로 유지한다.
        /// </summary>
        public static void Resolve(TextNavCommand command, string text, int select, out int cursorIndex, out int selectIndex)
        {
            int length = text?.Length ?? 0;
            switch (command)
            {
                case TextNavCommand.DocumentStart:
                    cursorIndex = 0;
                    selectIndex = 0;
                    return;
                case TextNavCommand.DocumentEnd:
                    cursorIndex = length;
                    selectIndex = length;
                    return;
                case TextNavCommand.SelectDocumentStart:
                    cursorIndex = 0;
                    selectIndex = Clamp(select, length);
                    return;
                case TextNavCommand.SelectDocumentEnd:
                    cursorIndex = length;
                    selectIndex = Clamp(select, length);
                    return;
                default:
                    cursorIndex = 0;
                    selectIndex = 0;
                    return;
            }
        }

        private static void ConsumeEvent()
        {
            Event current = Event.current;
            if (current == null)
                return;
            if (current.type == EventType.KeyDown || current.rawType == EventType.KeyDown)
                current.Use();
        }

        private static bool IsKeyDown(Event current)
        {
            if (current == null)
                return false;

            return current.type == EventType.KeyDown || current.rawType == EventType.KeyDown;
        }

        /// <summary>
        /// Ctrl 또는 Command가 눌렸는지 확인한다.
        /// <see cref="InputUtility"/>와 Event 속성/modifiers를 순서대로 본다.
        /// </summary>
        private static bool CtrlHeld(Event current)
        {
            if (InputUtility.IsCtrlOrCmdHeld())
                return true;

            if (current.control || current.command)
                return true;

#if RIMWORLD_1_7_OR_NEWER
            return (current.modifiers & (EventModifiers.Control | EventModifiers.Command)) != 0;
#else
            return false;
#endif
        }

        /// <summary>
        /// Shift가 눌렸는지 확인한다. <see cref="InputUtility"/>와 Event를 함께 본다.
        /// </summary>
        private static bool ShiftHeld(Event current)
        {
            if (InputUtility.IsShiftHeld())
                return true;

#if RIMWORLD_1_7_OR_NEWER
            if ((current.modifiers & EventModifiers.Shift) != 0)
                return true;
#endif
            return current.shift;
        }

#pragma warning disable RCS1163
        /// <summary>
        /// Alt가 눌렸는지 확인한다. true면 Ctrl 단축키를 거부한다.
        /// </summary>
        private static bool AltHeld(Event current)
        {
            if (InputUtility.IsAltHeld())
                return true;

#if RIMWORLD_1_7_OR_NEWER
            return (current.modifiers & EventModifiers.Alt) != 0;
#else
            return current.alt;
#endif
        }
#pragma warning restore RCS1163

        /// <summary>
        /// Home 또는 End인지 판별한다.
        /// keyCode가 없거나 Ctrl/Command 자체면 <see cref="InputUtility.WasKeyPressed"/>로 보완한다.
        /// </summary>
        private static KeyCode NavigationKey(Event current)
        {
            KeyCode key = current.keyCode;
            if (key == KeyCode.None || InputUtility.IsCtrlOrCmdKey(key))
            {
                if (InputUtility.WasKeyPressed(KeyCode.Home))
                    return KeyCode.Home;
                if (InputUtility.WasKeyPressed(KeyCode.End))
                    return KeyCode.End;
            }

            return key;
        }

        /// <summary>
        /// 소비한 Home/End 키를 이번 프레임 동안 기억한다.
        /// keyCode가 없거나 Ctrl/Command로 보고되면 명령에 맞는 Home/End로 보완한다.
        /// </summary>
        private static void Remember(Event current, TextNavCommand command)
        {
            KeyCode key = current?.keyCode ?? KeyCode.None;
#if RIMWORLD_1_7_OR_NEWER
            if (key == KeyCode.None)
                key = FallbackKey(command);
#else
            if (key == KeyCode.None || InputUtility.IsCtrlOrCmdKey(key))
                key = FallbackKey(command);
#endif
            TextShortcut.RememberConsumedKey(key);
        }

        private static KeyCode FallbackKey(TextNavCommand command)
        {
            switch (command)
            {
                case TextNavCommand.DocumentStart:
                case TextNavCommand.SelectDocumentStart:
                    return KeyCode.Home;
                default:
                    return KeyCode.End;
            }
        }

        private static int Clamp(int index, int length)
        {
            if (index < 0)
                return 0;
            if (index > length)
                return length;
            return index;
        }
    }
}
