using UnityEngine;
using Verse;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>
    /// <see cref="Patch.Patch_GUI_DoTextField"/>의 Harmony Prefix와 Postfix 사이에서 실행 취소 기록을 동기화한다.<br/>
    /// 같은 <see cref="Root.OnGUI"/> 호출에서는 <see cref="OnGUIScope.Begin"/>이 먼저 단축키를 예약하고,
    /// <see cref="TextFieldScope.Begin"/>이 명령을 적용한 뒤 원본 텍스트 필드가 실행되고
    /// <see cref="TextFieldScope.End"/>가 결과를 기록한다.<br/>
    /// PasswordField 내부에서 처리되거나 읽기 전용으로 판별된 입력란은
    /// 기록하지 않으며, 같은 컨트롤 ID에 남아 있는 기존 기록도 제거한다.
    /// </summary>
    internal static class TextFieldScope
    {
        /// <summary>
        /// 텍스트 필드의 내부 처리 전후에 공유하는 호출별 상태.<br/>
        /// 처리 전의 원문과 Undo/Redo 명령을 적용한 결과 텍스트, 커서 및 선택 위치를 보관하여
        /// 패치의 Prefix와 Postfix가 같은 결과를 원본 입력란에 반영하도록 한다.
        /// </summary>
        public sealed class InvocationState
        {
            /// <summary>
            /// <see cref="Patch.Patch_GUI_DoTextField"/>의 Prefix와 Postfix 모두 기록 처리를 건너뛸지 나타낸다.<br/>
            /// PasswordField 또는 읽기 전용 필드가 이에 해당한다.
            /// </summary>
            public bool Skip;

            /// <summary>
            /// <see cref="TextShortcut.TryClaim"/>이 명령을 가져오고
            /// <see cref="TextHistory.TryApply"/>가 대상 스택의 Snapshot까지 적용했는지 나타낸다.
            /// </summary>
            public bool CommandApplied;

            /// <summary>
            /// Prefix에서 Ctrl/Command(+Shift)+Home/End로 문서 맨앞/맨끝 커서/선택을 적용했는지 나타낸다.
            /// 텍스트는 바꾸지 않으므로 <see cref="End"/>는 <see cref="TextHistory.Observe"/>로 커서만 반영한다.
            /// </summary>
            public bool NavigationApplied;

            /// <summary>대상 IMGUI 컨트롤 ID.</summary>
            public int Id;

            /// <summary>
            /// RimWorld 1.7의 <c>GUI.SetNextControlName</c> 예약 이름.
            /// Postfix에서 예측 ID와 확정 ID가 다를 때 <see cref="TextHistories.Remap"/>에 쓴다.
            /// </summary>
            public string ControlName;

            /// <summary>Prefix가 명령을 적용하기 전에 원본 입력란에서 받은 문자열.</summary>
            public string OriginalText = "";

            /// <summary>Undo 또는 Redo 스택에서 선택되어 원본 입력란에 반영할 문자열.</summary>
            public string Text = "";

            /// <summary>선택된 Snapshot의 커서 위치.</summary>
            public int CursorIndex;

            /// <summary>
            /// 선택된 Snapshot의 선택 기준점(anchor).
            /// <see cref="CursorIndex"/>와 함께 실행 취소 또는 다시 실행 후의 선택 범위를 나타낸다.
            /// </summary>
            public int SelectIndex;
        }

        /// <summary>
        /// 텍스트 필드의 내부 처리 전에 기록을 준비한다.<br/>
        /// 외부에서 텍스트가 바뀌었다면 설정에 따른 교체 정책을 적용하고,
        /// <see cref="OnGUIScope.Begin"/>이 <see cref="TextShortcut.Arm"/>으로 예약한 명령이 있으면
        /// Undo 또는 Redo 스택의 Snapshot을 현재 기록의 텍스트와 커서/선택 위치로 만든다.<br/>
        /// Undo/Redo가 아니면 <see cref="TextNavigation.TryClaim"/>으로
        /// Ctrl/Command(+Shift)+Home/End 문서 이동을 적용할 수 있다.<br/>
        /// 예약이 없고 이번 프레임에 아직 명령을 처리하지 않았다면,
        /// 포커스된 입력란에서 현재 키 이벤트를 직접 판별할 수 있다.
        /// Snapshot이 적용되면 <see cref="InvocationState.CommandApplied"/>가,
        /// 문서 이동만 적용되면 <see cref="InvocationState.NavigationApplied"/>가 참이다.
        /// </summary>
        public static InvocationState Begin(
            int id,
            string text,
            int cursor,
            int select,
            bool cursorKnown,
            Window owner,
            bool readOnly,
            string controlName = null)
        {
            // Postfix에서 Undo/Redo 적용 전후의 문자열을 비교해 GUI.changed를 보정할 수 있도록 원문을 보관한다.
            var state = new InvocationState { Id = id, ControlName = controlName, OriginalText = text ?? "" };
            if (PasswordFieldScope.IsDrawing || readOnly)
            {
                // PasswordField에는 이벤트 종류에 따라 마스크 문자열만 전달될 수 있고,
                // 읽기 전용 필드는 사용자가 편집할 수 없으므로 둘 다 실행 취소 기록에서 제외한다.
                state.Skip = true;
                // 같은 컨트롤 ID가 이전에 일반 입력란에 사용됐을 수 있으므로 남은 기록과 예약 명령도 제거한다.
                TextHistories.Forget(id);
                return state;
            }

#if RIMWORLD_1_7_OR_NEWER
            // 이름 있는 입력란은 포커스 이름이 같으면 keyboardControl을 확정 ID로 본다.
            if (string.IsNullOrEmpty(controlName) == false
                && GUI.GetNameOfFocusedControl() == controlName
                && GUIUtility.keyboardControl != 0)
            {
                id = GUIUtility.keyboardControl;
                state.Id = id;
                cursorKnown = true;
            }
#endif

            // 포커스는 TextShortcut.TryClaim/TextNavigation.TryClaim의 직접 판별 경로에 필요하다.
            // Arm으로 예약된 명령은 아직 포커스가 없어도 armedId가 일치하면 가져갈 수 있다.
            bool focusedNow = GUIUtility.keyboardControl == id;
            // 기존 기록을 가져오거나 새로 만들고, 호출자가 바꾼 문자열은 외부 변경 정책에 따라 채택한다.
            // controlName이 있으면 이전 ID의 기록을 이어 받는다.
            TextHistory history = TextHistories.Prepare(id, text, cursor, select, cursorKnown, owner, controlName);
            if (focusedNow)
                TextHistories.NoteFocus(id);

            // TextShortcut.TryClaim은 OnGUIScope.Begin이 TextShortcut.Arm으로 예약한 명령이나
            // 포커스된 입력란에서 직접 판별한 현재 키 이벤트의 명령을 가져와 이벤트를 소비한다.
            // TextHistory.TryApply는 Undo/Redo에 맞는 스택이 비어 있지 않을 때만 Snapshot을 현재 기록으로 만든다.
            // 따라서 스택이 비어 CommandApplied가 false여도 설정에서 활성화된 단축키 이벤트는 이미 소비된다.
            if (TextShortcut.TryClaim(id, focusedNow, out TextCommand command))
            {
                if (history.TryApply(command))
                {
                    // 명령 회수와 Snapshot 적용이 모두 성공한 경우에만 Prefix와 Postfix가 원본 입력란을 변경한다.
                    state.CommandApplied = true;
                    state.Text = history.Text;
                    state.CursorIndex = history.Cursor;
                    state.SelectIndex = history.Select;
                }

                return state;
            }

            // Undo/Redo가 아니면 문서 맨앞/맨끝 이동을 시도한다. 텍스트는 그대로 두고 커서/선택만 바꾼다.
            if (TextNavigation.TryClaim(id, focusedNow, out TextNavCommand nav))
            {
                TextNavigation.Resolve(nav, history.Text, history.Select, out int navCursor, out int navSelect);
                state.NavigationApplied = true;
                state.Text = history.Text;
                state.CursorIndex = navCursor;
                state.SelectIndex = navSelect;
            }

            return state;
        }

        /// <summary>
        /// 텍스트 필드의 내부 처리 후 변경된 문자열, 커서 및 선택 영역을 기록에 반영한다.<br/>
        /// 명령을 적용한 호출은 그 결과를 새 사용자 편집으로 다시 기록하지 않도록
        /// 새 단계를 만들지 않고 현재 상태만 확정한다.
        /// </summary>
        public static void End(InvocationState state, string text, int cursor, int select, bool cursorKnown)
        {
            // TextFieldScope.Begin에서 제외한 PasswordField와 읽기 전용 필드는 Postfix에서도 기록을 남기지 않는다.
            if (state?.Skip is not false)
                return;

            // 원본 메서드 처리 중 포커스가 정해졌을 수도 있으므로 최종 포커스 대상을 다시 반영한다.
            if (GUIUtility.keyboardControl == state.Id)
                TextHistories.NoteFocus(state.Id);

            // 정상적으로 TextFieldScope.Begin을 거쳤다면 기록이 있지만, 외부 정리로 사라진 경우에는 안전하게 중단한다.
            if (!TextHistories.TryGet(state.Id, out TextHistory history))
                return;

            text ??= "";
            // 이번 프레임에도 그려진 입력란임을 표시하여 Repaint의 TextHistories.Prune에서 삭제되지 않게 한다.
            history.LastSeenFrame = Time.frameCount;
            if (state.CommandApplied)
            {
                // TextFieldPatch Prefix가 적용한 Snapshot의 최종 텍스트와 커서 상태만 확정한다.
                // TextHistory.Observe를 호출하면 Undo/Redo 결과가 새 사용자 편집 단계가 되므로 Commit을 사용한다.
                history.Commit(text, cursor, select, cursorKnown);
                return;
            }

            if (!cursorKnown)
            {
                // 포커스가 없어 Unity의 실제 커서 위치를 읽지 못한 경우에는 마지막으로 기록한 위치를 유지한다.
                cursor = history.Cursor;
                select = history.Select;
            }

            // Undo/Redo가 아닌 원본 TextField 처리 결과와 문서 맨앞/맨끝 커서 이동을
            // 일반 입력으로 관찰한다. 텍스트가 같고 커서만 바뀌면 Snapshot은 추가되지 않는다.
            history.Observe(text, cursor, select, cursorKnown);
        }
    }
}
