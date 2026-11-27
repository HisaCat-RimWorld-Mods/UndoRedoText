#if RIMWORLD_1_7_OR_NEWER
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using HisaCat.UndoRedoText.Core.Patch;
using UnityEngine;

namespace HisaCat.UndoRedoText.Accessors
{
    /// <summary>
    /// RimWorld 1.7 빌드에 포함된 <see cref="UnityEngine.GUI"/>의 비공개 상태에 접근하여
    /// 텍스트 필드의 컨트롤 ID와 커서, 선택 위치를 동기화한다.<br/>
    /// 이 버전의 텍스트 필드는 이름 또는 화면 위치에서 ID를 계산하므로,
    /// 같은 계산을 재현하여 키보드 포커스와 실행 취소 기록을 연결한다.
    /// </summary>
    internal static class Acc_GUI
    {
        private static FieldInfo nextControlName;
        private static FieldInfo nameOccurrences;
        private static FieldInfo nameToId;
        private static FieldInfo repeatedNameToId;
        private static FieldInfo nextNamedControlId;
        private static FieldInfo caretIndex;
        private static FieldInfo selectAnchor;
        private static FieldInfo syncedEditorId;
        private static FieldInfo syncedCaret;
        private static FieldInfo syncedAnchor;
        private static MethodInfo controlIdFor;
        private static MethodInfo repeatedTryGet;

        /// <summary>
        /// GUI 전역 상태의 커서 위치를 읽는다. <see cref="Prepare"/>가 성공한
        /// <see cref="Patch_GUI_DoTextField"/>의 포커스된 텍스트 필드 Prefix/Postfix에서만 사용한다.
        /// </summary>
        public static int Caret => (int)caretIndex.GetValue(null);

        /// <summary>
        /// GUI 전역 상태의 선택 기준점을 읽는다. <see cref="Prepare"/>가 성공한
        /// <see cref="Patch_GUI_DoTextField"/>의 포커스된 텍스트 필드 Prefix/Postfix에서만 사용한다.
        /// </summary>
        public static int Anchor => (int)selectAnchor.GetValue(null);

        /// <summary>
        /// 필수 비공개 GUI 필드와 메서드를 찾아 연결한다. 필수 멤버가 없으면 실패한다.<br/>
        /// <c>_syncedEditorId</c> 등 동기화 보조 필드는 없어도 기본 커서 반영이 가능하므로 선택적으로 사용한다.
        /// <c>_repeatedNameToId.TryGetValue</c>는 같은 이름이 반복된 컨트롤의 ID를 정확히 예측하는 데
        /// 필요하므로 찾지 못하면 <see cref="Patch_GUI_DoTextField"/> 전체 바인딩을 실패시킨다.
        /// </summary>
        public static bool Prepare()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            nextControlName = typeof(GUI).GetField("_nextControlName", flags);
            nameOccurrences = typeof(GUI).GetField("_nameOccurrences", flags);
            nameToId = typeof(GUI).GetField("_nameToId", flags);
            repeatedNameToId = typeof(GUI).GetField("_repeatedNameToId", flags);
            nextNamedControlId = typeof(GUI).GetField("_nextNamedControlId", flags);
            caretIndex = typeof(GUI).GetField("_caretIndex", flags);
            selectAnchor = typeof(GUI).GetField("_selectAnchor", flags);
            syncedEditorId = typeof(GUI).GetField("_syncedEditorId", flags);
            syncedCaret = typeof(GUI).GetField("_syncedCaret", flags);
            syncedAnchor = typeof(GUI).GetField("_syncedAnchor", flags);
            controlIdFor = AccessTools.Method(typeof(GUI), "ControlIdFor", new[] { typeof(Rect) });
            if (nextControlName == null || nameOccurrences == null || nameToId == null || repeatedNameToId == null
                || nextNamedControlId == null || caretIndex == null || selectAnchor == null || controlIdFor == null)
            {
                return false;
            }

            repeatedTryGet = repeatedNameToId.FieldType.GetMethod("TryGetValue");
            return repeatedTryGet != null;
        }

        /// <summary>
        /// <c>GUI.SetNextControlName</c>으로 예약된 다음 컨트롤 이름을 소비하지 않고 읽는다.
        /// Prefix에서 이름 있는 입력란의 기록/포커스를 맞출 때 사용한다.
        /// </summary>
        public static string PeekNextControlName()
            => nextControlName.GetValue(null) as string;

        /// <summary>
        /// <c>_nameToId</c>에 등록된 컨트롤 이름의 확정 ID를 읽는다.
        /// <c>TextFieldImpl</c>이 이름을 소비한 뒤 Prefix 예측 ID와 대조할 때 사용한다.
        /// </summary>
        public static bool TryGetIdForName(string name, out int id)
        {
            id = 0;
            if (string.IsNullOrEmpty(name))
                return false;

            var named = (Dictionary<string, int>)nameToId.GetValue(null);
            return named.TryGetValue(name, out id);
        }

        /// <summary>
        /// <c>TextFieldImpl</c>이 이름/위치를 소비하기 전에 할당될 컨트롤 ID를 예측한다.<br/>
        /// 이름이 있고 그 이름에 이미 포커스가 있으면 <see cref="GUIUtility.keyboardControl"/>을 쓴다.
        /// 이름만으로 새로 계산한 예측 ID와 포커스 ID가 어긋나면 단축키 예약/기록 조회가 실패한다.<br/>
        /// 그 외에는 이름 등장 횟수로 최초/반복 ID를 고르고, 이름이 없으면 <c>ControlIdFor(rect)</c>를 쓴다.
        /// Harmony Prefix에서만 호출해야 한다.
        /// </summary>
        public static int PredictId(Rect rect)
        {
            if (nextControlName.GetValue(null) is not string name)
                return (int)controlIdFor.Invoke(null, new object[] { rect });

            // 이미 포커스된 이름이면 keyboardControl이 확정 ID다.
            if (GUIUtility.keyboardControl != 0 && GUI.GetNameOfFocusedControl() == name)
                return GUIUtility.keyboardControl;

            var occurrences = (Dictionary<string, int>)nameOccurrences.GetValue(null);
            occurrences.TryGetValue(name, out int occurrence);
            if (occurrence == 0)
            {
                var named = (Dictionary<string, int>)nameToId.GetValue(null);
                if (named.TryGetValue(name, out int namedId))
                    return namedId;
                return (int)nextNamedControlId.GetValue(null);
            }

            if (TryGetRepeated(name, occurrence, out int repeatedId))
                return repeatedId;
            return (int)nextNamedControlId.GetValue(null);
        }

        /// <summary>
        /// <see cref="TextFieldScope.Begin"/>에서 결정한 텍스트와 커서, 선택 위치를
        /// GUI의 전역 커서 필드와 컨트롤 ID별 <see cref="TextEditor"/>에 함께 반영한다.<br/>
        /// <c>_caretIndex</c>와 <c>_selectAnchor</c>는 현재 텍스트 필드가 사용할 위치이며,
        /// <see cref="TextEditor"/>는 같은 값을 컨트롤별로 호출 사이에도 유지한다.
        /// 존재하는 경우 <c>_syncedEditorId</c>, <c>_syncedCaret</c>, <c>_syncedAnchor</c>도
        /// 갱신하여 Unity의 커서 동기화 과정이 이전 위치를 다시 덮어쓰지 않게 한다.
        /// <paramref name="id"/>는 같은 <c>TextFieldImpl</c> 호출 전에 <see cref="PredictId"/>로 구한 값이어야 한다.
        /// </summary>
        public static void ApplyCaret(int id, string text, int cursorIndex, int selectIndex)
        {
            caretIndex.SetValue(null, cursorIndex);
            selectAnchor.SetValue(null, selectIndex);
            var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), id);
            editor.text = text ?? "";
            editor.cursorIndex = cursorIndex;
            editor.selectIndex = selectIndex;
            syncedEditorId?.SetValue(null, id);
            syncedCaret?.SetValue(null, cursorIndex);
            syncedAnchor?.SetValue(null, selectIndex);
        }

        /// <summary>
        /// Unity의 <c>_repeatedNameToId</c> 맵에서 이름과 등장 순번 튜플에 대응하는 컨트롤 ID를 구한다.<br/>
        /// 구체적인 사전 형식이 비공개이므로 <c>TryGetValue((name, occurrence), out id)</c>를
        /// <c>MethodInfo.Invoke</c>로 호출하고 두 번째 인수에서 출력값을 읽는다.
        /// </summary>
        private static bool TryGetRepeated(string name, int occurrence, out int id)
        {
            id = 0;
            object map = repeatedNameToId.GetValue(null);
            // MethodInfo.Invoke는 out 인수를 배열에 다시 기록하므로 args[1]이 조회된 컨트롤 ID가 된다.
            var args = new object[] { (name, occurrence), 0 };
            if (repeatedTryGet.Invoke(map, args) is bool found && found)
            {
                id = (int)args[1];
                return true;
            }

            return false;
        }
    }
}
#endif
