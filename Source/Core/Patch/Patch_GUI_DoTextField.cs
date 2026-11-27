#if RIMWORLD_1_7_OR_NEWER
using HisaCat.UndoRedoText.Accessors;
#endif
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace HisaCat.UndoRedoText.Core.Patch
{
    /// <summary>
    /// Unity IMGUI가 텍스트 입력을 실제로 처리하는 <c>GUI.TextFieldImpl</c>(1.7 이상) 또는
    /// <c>GUI.DoTextField</c>(1.6 이하)를 패치한다.<br/>
    /// Harmony Prefix는 <see cref="TextFieldScope.Begin"/>으로 기록과 Undo/Redo 결과를 준비하고,
    /// Postfix는 같은 <see cref="TextFieldScope.InvocationState"/>를 받아
    /// <see cref="TextFieldScope.End"/>로 원본 메서드의 처리 결과를 기록한다.
    /// 두 패치 모두 원본 실행을 막지 않는다.<br/>
    /// 버전별 패치 대상은 <see cref="Prepare"/>로 선택, <see cref="TargetMethod"/>가 Harmony에 반환.
    /// </summary>
    [HarmonyPatch]
    internal static class Patch_GUI_DoTextField
    {
        private static MethodBase textField;

        /// <summary>
        /// RimWorld 버전에 따라 텍스트 입력을 처리하는 Unity 내부 메서드가 다르므로,
        /// 현재 버전에 맞는 패치 대상을 찾는다.<br/>
        /// 1.6 이하에서는 여러 <c>GUI.DoTextField</c> 오버로드가 최종적으로 호출하는 8개 매개변수 오버로드를 형식으로 찾아 선택한다.<br/>
        /// 1.7 이상에서는 <c>GUI.TextFieldImpl</c>과 컨트롤 ID, 커서 동기화에 필요한 비공개 멤버를 찾는다.<br/>
        /// 필요한 메서드나 멤버를 찾지 못하면 <see cref="Patch_GUI_DoTextField"/> 적용을 건너뛴다.
        /// 이 경우 입력 기록이 생성되지 않으므로 <see cref="Patch_Root_OnGUI"/>,
        /// <see cref="Patch_GUI_PasswordField"/>, <see cref="Patch_KeyBindingDef_JustPressed"/>도
        /// 단축키를 소비하거나 기록 상태를 바꾸지 않고 기능 전체가 사실상 비활성화된다.
        /// </summary>
        [HarmonyPrepare]
        private static bool Prepare()
        {
#if RIMWORLD_1_7_OR_NEWER
            if (!Acc_GUI.Prepare())
            {
                Logger.Error("Could not bind the text field. Undo and redo were not applied.");
                return false;
            }

            textField = AccessTools.Method(typeof(GUI), "TextFieldImpl");
#else
            textField = AccessTools.Method(typeof(GUI), "DoTextField", new[]
            {
                typeof(Rect), typeof(int), typeof(GUIContent), typeof(bool),
                typeof(int), typeof(GUIStyle), typeof(string), typeof(char),
            });
#endif
            if (textField != null) return true;

            Logger.Error("Could not find the text field method. Undo and redo were not applied.");
            return false;
        }

        /// <summary><see cref="Prepare"/>에서 선택한 버전별 텍스트 필드 메서드를 반환한다.</summary>
        [HarmonyTargetMethod]
        private static MethodBase TargetMethod() => textField;

        /// <summary>
        /// RimWorld의 읽기 전용 텍스트 영역에 사용하는 스타일인지 판별한다.<br/>
        /// RimWorld 1.4~1.7의 <c>Widgets.TextArea</c>는 모두 읽기 전용 플래그를 Unity에 전달하지 않고
        /// 다음과 같이 전용 스타일을 선택하므로, 내부 패치 지점에서는 스타일로 역추론해야 한다.
        /// <code>
        /// return GUI.TextArea(rect, text,
        ///     readOnly ? Text.CurTextAreaReadOnlyStyle : Text.CurTextAreaStyle);
        /// </code>
        /// 같은 버전의 <c>Text</c> 정적 초기화도 모두 다음과 같이 전용 스타일을 만든다.
        /// <code>
        /// textAreaReadOnlyStyles [k] = new GUIStyle (textAreaStyles [k]);
        /// GUIStyle obj = textAreaReadOnlyStyles [k];
        /// obj.normal.background = null;
        /// obj.active.background = null;
        /// obj.onHover.background = null;
        /// obj.hover.background = null;
        /// obj.onFocused.background = null;
        /// obj.focused.background = null;
        /// </code>
        /// 1.4~1.6의 <c>GUI.DoTextField</c>에는 별도의 읽기 전용 판정이 없으므로
        /// 이 모드가 위 스타일 규칙을 직접 판별하여 기록에서 제외한다.
        /// 1.7의 <c>GUI.TextFieldImpl</c>은 같은 스타일 특징으로 입력도 직접 차단한다.<br/>
        /// 먼저 전용 스타일 객체와 직접 비교하고, 일치하지 않으면
        /// 1.4~1.7의 읽기 전용 스타일에 공통인 이름과 배경 설정으로 다시 판별한다.
        /// </summary>
        private static bool IsReadOnly(GUIStyle style, bool multiline)
        {
            // RimWorld의 읽기 전용 API는 여러 줄 TextArea에만 제공되며 항상 전용 스타일을 전달한다.
            if (!multiline || style == null)
                return false;

            // Widgets.TextArea(readOnly: true)가 전달하는 기본 스타일은 같은 객체이므로 정확히 판별할 수 있다.
            if (ReferenceEquals(style, Verse.Text.CurTextAreaReadOnlyStyle))
                return true;

            // 다른 모드가 읽기 전용 스타일을 복제하거나 동등한 스타일을 새로 만들면 위 참조 비교는 실패한다.
            // CurTextAreaReadOnlyStyle은 GUI.skin.textField에서 이어진 "textfield" 이름을 유지한다.
            // "textarea"는 GUI.skin.textArea를 기반으로 만든 동등한 스타일도 지원하기 위해 함께 허용한다.
            // 두 이름으로 제한해야 배경만 없는 다른 GUIStyle을 읽기 전용으로 오인하지 않는다.
            string name = style.name;
            if (name != "textfield" && name != "textarea") return false;

            // 1.7 TextFieldImpl은 multiline이고 스타일 이름이 textfield/textarea이며
            // normal, focused 배경이 모두 null이면 readOnly로 판정해 일반 문자 입력을 차단한다.
            // 1.4~1.6은 Widgets.TextArea가 readOnly 인자로 CurTextAreaReadOnlyStyle을 선택할 뿐,
            // DoTextField에는 플래그나 입력 차단 판정이 전달되지 않는다. 따라서 이 모드가 스타일로 식별한다.
            // active, hover 등 나머지 상태의 배경은 1.7의 입력 차단 판정에 사용되지 않으므로 확인하지 않는다.
            return style.normal.background == null && style.focused.background == null;
        }

        /// <summary>
        /// 현재 그리는 입력란의 기록을 윈도우가 닫힐 때 제거할 수 있도록 소유 윈도우를 반환한다.
        /// <see cref="Find.WindowStack"/>이 없으면 소유자 없이 기록하며 <see cref="TextHistories.Prune"/>으로 정리한다.
        /// </summary>
        private static Window CurrentWindow()
        {
            WindowStack stack = Find.WindowStack;
            return stack?.currentlyDrawnWindow;
        }

#if RIMWORLD_1_7_OR_NEWER
        /// <summary>
        /// 1.7의 <c>GUI.TextFieldImpl</c>이 이름/위치 상태를 소비하기 전에 컨트롤 ID를 예측하고,
        /// <see cref="TextFieldScope.Begin"/>의 Undo/Redo 결과를 원본 메서드의 문자열 인수와 편집 상태에 반영한다.
        /// </summary>
        [HarmonyPrefix]
        private static void Prefix(Rect rect, ref string text, GUIStyle style, bool multiline, out TextFieldScope.InvocationState __state)
        {
            // SetNextControlName 예약값(예: QuickSearchWidget_*, RenameField). 소비하지 않고 읽는다.
            string controlName = Acc_GUI.PeekNextControlName();
            int id = Acc_GUI.PredictId(rect);
            bool focused = GUIUtility.keyboardControl == id;
            // 예측 ID와 keyboardControl이 달라도 포커스 이름이 같으면 그 ID를 쓴다.
            if (focused == false
                && string.IsNullOrEmpty(controlName) == false
                && GUI.GetNameOfFocusedControl() == controlName
                && GUIUtility.keyboardControl != 0)
            {
                id = GUIUtility.keyboardControl;
                focused = true;
            }

            __state = TextFieldScope.Begin(
                id,
                text,
                focused ? Acc_GUI.Caret : 0,
                focused ? Acc_GUI.Anchor : 0,
                focused,
                CurrentWindow(),
                IsReadOnly(style, multiline),
                controlName);
            // TextFieldScope.Begin이 Undo/Redo Snapshot 또는 문서 맨앞/맨끝 커서 이동을 적용했을 수 있다.
            // 둘 다 아니면 원본 입력 상태를 그대로 처리한다.
            if (__state.CommandApplied == false && __state.NavigationApplied == false)
                return;

            // CommandApplied이면 Undo/Redo Snapshot 문자열을, NavigationApplied이면 기존 문자열을 유지한다.
            // text 인수를 맞춘 뒤 커서/선택만 반영한다.
            text = __state.Text;
            Acc_GUI.ApplyCaret(__state.Id, __state.Text, __state.CursorIndex, __state.SelectIndex);
        }

        /// <summary>
        /// 1.7의 <c>GUI.TextFieldImpl</c> 반환 문자열과 전역 편집 상태를 확정하고,
        /// 최종 결과를 <see cref="TextFieldScope.End"/>에 전달한다.
        /// </summary>
        [HarmonyPostfix]
        private static void Postfix(ref string __result, TextFieldScope.InvocationState __state)
        {
            // __state가 없거나 PasswordField/읽기 전용 필드로 Skip된 호출은 기록 동기화에서 제외한다.
            if (__state?.Skip is not false)
                return;

            // 이름 소비 후 확정 ID가 Prefix 예측과 다르면 기록을 옮긴다.
            if (string.IsNullOrEmpty(__state.ControlName) == false
                && Acc_GUI.TryGetIdForName(__state.ControlName, out int actualId)
                && actualId != __state.Id)
            {
                TextHistories.Remap(__state.Id, actualId);
                __state.Id = actualId;
            }

            // Prefix에서 Undo/Redo 또는 문서 이동 결과를 넣은 호출이면, 원본 메서드가 처리 중 바꿀 수 있는
            // 반환 문자열과 전역 커서/선택 상태를 같은 결과로 다시 확정한다.
            if (__state.CommandApplied || __state.NavigationApplied)
            {
                __result = __state.Text;
                Acc_GUI.ApplyCaret(__state.Id, __state.Text, __state.CursorIndex, __state.SelectIndex);
                // Undo/Redo로 문자열이 바뀐 경우에만 GUI.changed를 직접 설정한다.
                // 문서 이동은 텍스트가 같으므로 변경으로 표시하지 않는다.
                if (__state.CommandApplied && __state.Text != __state.OriginalText)
                    GUI.changed = true;
            }

            bool focused = GUIUtility.keyboardControl == __state.Id;
            // 최종 반환 문자열과 GUI 전역 커서 위치를 기록에 전달한다.
            // CommandApplied이면 Commit으로 확정하고, 아니면 Observe로 일반 편집/커서 이동을 반영한다.
            TextFieldScope.End(
                __state,
                __result,
                focused ? Acc_GUI.Caret : 0,
                focused ? Acc_GUI.Anchor : 0,
                focused);
        }
#else
        /// <summary>
        /// 1.4~1.6의 <c>GUI.DoTextField</c>가 받은 <see cref="GUIContent"/>와 컨트롤별
        /// <see cref="TextEditor"/>를 읽어 <see cref="TextFieldScope.Begin"/>의 Undo/Redo 결과를 반영한다.
        /// </summary>
        [HarmonyPrefix]
        private static void Prefix(int id, GUIContent content, bool multiline, GUIStyle style, out TextFieldScope.InvocationState __state)
        {
            if (content == null)
            {
                // 추적할 문자열이 없으므로 readOnly: true로 TextFieldScope.Begin의 Skip 경로를 사용해
                // 같은 컨트롤 ID의 기존 기록과 예약 명령을 제거하고 이 호출을 건너뛴다.
                __state = TextFieldScope.Begin(id, "", 0, 0, false, CurrentWindow(), true);
                return;
            }

            TextEditor editor = Editor(id);
            bool focused = GUIUtility.keyboardControl == id;
            __state = TextFieldScope.Begin(
                id,
                content.text,
                focused ? editor.cursorIndex : 0,
                focused ? editor.selectIndex : 0,
                focused,
                CurrentWindow(),
                IsReadOnly(style, multiline));
            // TextFieldScope.Begin이 Undo/Redo Snapshot 또는 문서 맨앞/맨끝 커서 이동을 적용했을 수 있다.
            // 둘 다 아니면 원본 입력 상태를 그대로 처리한다.
            if (__state.CommandApplied == false && __state.NavigationApplied == false)
                return;

            // CommandApplied이면 Undo/Redo Snapshot 문자열을, NavigationApplied이면 기존 문자열을 유지한다.
            content.text = __state.Text;
            ApplyEditor(editor, __state.Text, __state.CursorIndex, __state.SelectIndex);
        }

        /// <summary>
        /// 1.4~1.6의 <c>GUI.DoTextField</c>가 갱신한 <see cref="GUIContent"/>와
        /// <see cref="TextEditor"/>를 확정하고 최종 결과를 <see cref="TextFieldScope.End"/>에 전달한다.
        /// </summary>
        [HarmonyPostfix]
        private static void Postfix(int id, GUIContent content, TextFieldScope.InvocationState __state)
        {
            // PasswordField, 읽기 전용 필드 또는 문자열이 없는 호출은 기록 동기화에서 제외한다.
            if (__state?.Skip is not false || content == null)
                return;

            TextEditor editor = Editor(id);
            // Prefix에서 Undo/Redo 또는 문서 이동 결과를 넣은 호출이면, 원본 메서드가 처리 중 바꿀 수 있는
            // GUIContent 문자열과 TextEditor의 커서/선택 상태를 같은 결과로 다시 확정한다.
            if (__state.CommandApplied || __state.NavigationApplied)
            {
                content.text = __state.Text;
                ApplyEditor(editor, __state.Text, __state.CursorIndex, __state.SelectIndex);
                // Undo/Redo로 문자열이 바뀐 경우에만 GUI.changed를 직접 설정한다.
                if (__state.CommandApplied && __state.Text != __state.OriginalText)
                    GUI.changed = true;
            }

            bool focused = GUIUtility.keyboardControl == id;
            // 최종 GUIContent 문자열과 TextEditor의 커서 위치를 기록에 전달한다.
            // CommandApplied이면 Commit으로 확정하고, 아니면 Observe로 일반 편집/커서 이동을 반영한다.
            TextFieldScope.End(
                __state,
                content.text,
                focused ? editor.cursorIndex : 0,
                focused ? editor.selectIndex : 0,
                focused);
        }

        /// <summary>
        /// RimWorld 1.6 이하 패치 분기에서 컨트롤 ID에 연결된 <see cref="TextEditor"/> 상태를 가져온다.
        /// Unity는 텍스트와 커서, 선택 위치를 이 객체에 호출 사이에도 유지한다.
        /// </summary>
        private static TextEditor Editor(int id) => (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), id);

        /// <summary>
        /// <see cref="TextFieldScope.Begin"/>에서 결정한 텍스트와 커서, 선택 위치를
        /// Unity의 내부 편집 상태인 <see cref="TextEditor"/>에 복사한다.<br/>
        /// <c>GUI.TextField</c>에 전달하는 문자열은 화면에 표시하고 반환할 텍스트를 정하지만,
        /// 커서와 선택 영역은 컨트롤 ID별 <see cref="TextEditor"/>가 별도로 유지한다.
        /// 따라서 실행 취소 또는 다시 실행 결과를 온전히 적용하려면 양쪽 상태를 함께 맞춰야 한다.
        /// RimWorld 1.7 이상에서는 <c>Acc_GUI.ApplyCaret</c>가 같은 역할을 한다.
        /// </summary>
        private static void ApplyEditor(TextEditor editor, string text, int cursorIndex, int selectIndex)
        {
            editor.text = text ?? "";
            editor.cursorIndex = cursorIndex;
            editor.selectIndex = selectIndex;
        }
#endif
    }
}
