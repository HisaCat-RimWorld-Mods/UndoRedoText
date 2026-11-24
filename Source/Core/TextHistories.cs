using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>
    /// IMGUI 컨트롤 ID별 <see cref="TextHistory"/>를 생성하고 수명을 관리한다.<br/>
    /// 소유 윈도우가 닫히거나 입력란이 화면에서 사라지면 해당 기록을 제거한다.<br/>
    /// 논리적 대상은 컨트롤 ID와 전달된 문자열 변화로만 구분하므로, 게임이 같은 ID를 다른 대상에
    /// 재사용하면서 같은 문자열을 전달하면 대상 교체를 감지하지 못하고 기존 기록을 이어서 사용한다.
    /// </summary>
    internal static class TextHistories
    {
        /// <summary>IMGUI 컨트롤 ID별 실행 취소 기록.</summary>
        private static readonly Dictionary<int, TextHistory> histories = new();

        /// <summary>제거할 컨트롤 ID를 임시로 담는 재사용 버퍼.</summary>
        private static readonly List<int> removeBuffer = new();

        /// <summary>마지막으로 확인한 포커스 입력란 ID. 일시적인 포커스 ID 0을 보완할 때 사용한다.</summary>
        private static int lastFocusedId;

        /// <summary>
        /// 컨트롤 ID에 연결된 기록을 가져온다.
        /// <see cref="Forget"/>이나 <see cref="Prune"/>으로 이미 제거되었을 수 있으므로
        /// <see cref="TextFieldScope.End"/>가 안전하게 존재 여부를 확인할 때 사용한다.
        /// </summary>
        public static bool TryGet(int id, out TextHistory history)
            => histories.TryGetValue(id, out history);

        /// <summary>
        /// 입력란의 기존 기록을 가져오거나 현재 상태로 새 기록을 만든다.<br/>
        /// 기존 기록에서 문자열이 달라졌으면 <see cref="TextHistory.AdoptExternal"/>로
        /// 게임 또는 호출자가 바꾼 값으로 처리하고, 커서 위치를 알 수 없으면 기록된 위치를 유지한다.<br/>
        /// 소유 윈도우와 마지막 표시 프레임도 갱신하여 <see cref="ClearWindow"/>와
        /// <see cref="Prune"/>이 기록의 수명을 판단할 수 있게 한다.
        /// </summary>
        public static TextHistory Prepare(int id, string text, int cursor, int select, bool cursorKnown, Window owner)
        {
            bool hasWindow = owner != null;
            text ??= "";
            if (!histories.TryGetValue(id, out TextHistory history))
            {
                history = new TextHistory
                {
                    Text = text,
                    Cursor = cursorKnown ? Clamp(text, cursor) : 0,
                    Select = cursorKnown ? Clamp(text, select) : 0,
                    HasWindow = hasWindow,
                    WindowId = hasWindow ? owner.ID : 0,
                    LastSeenFrame = Time.frameCount,
                };
                histories.Add(id, history);
                return history;
            }

            history.HasWindow = hasWindow;
            history.WindowId = hasWindow ? owner.ID : 0;
            history.LastSeenFrame = Time.frameCount;
            if (!cursorKnown)
            {
                cursor = history.Cursor;
                select = history.Select;
            }

            if (history.Text != text)
                history.AdoptExternal(text, cursor, select);
            return history;
        }

        /// <summary>
        /// 지정한 윈도우가 소유한 모든 입력란 기록과 예약 명령을 제거한다.
        /// <see cref="Patch.TextWindowClosePatch"/>가 <see cref="Window.Close"/> 본문 실행 전에 호출한다.
        /// </summary>
        public static void ClearWindow(Window window)
        {
            if (window == null)
                return;

            foreach (KeyValuePair<int, TextHistory> pair in histories)
            {
                if (pair.Value.HasWindow && pair.Value.WindowId == window.ID)
                    removeBuffer.Add(pair.Key);
            }

            for (int i = 0; i < removeBuffer.Count; i++)
                Forget(removeBuffer[i]);
            removeBuffer.Clear();
        }

        /// <summary>
        /// Repaint 이벤트에서 닫힌 윈도우의 기록과 이번 프레임에 그려지지 않은 비포커스 기록을 제거한다.<br/>
        /// <see cref="GUIUtility.keyboardControl"/> 또는 <see cref="lastFocusedId"/>와 일치하는 기록은
        /// 키 이벤트에서 컨트롤 ID가 일시적으로 0이 되는 동안에도 유지한다.
        /// </summary>
        public static void Prune()
        {
            Event current = Event.current;
            if (current == null || current.type != EventType.Repaint)
                return;

            int frame = Time.frameCount;
            int focused = GUIUtility.keyboardControl;
            foreach (KeyValuePair<int, TextHistory> pair in histories)
            {
                TextHistory history = pair.Value;
                bool closed = history.HasWindow && Find.WindowStack != null && !IsWindowOpen(history.WindowId);
                bool stillFocused = pair.Key == focused || pair.Key == lastFocusedId;
                if (closed || (history.LastSeenFrame != frame && !stillFocused))
                    removeBuffer.Add(pair.Key);
            }

            for (int i = 0; i < removeBuffer.Count; i++)
                Forget(removeBuffer[i]);
            removeBuffer.Clear();

            if (!histories.ContainsKey(lastFocusedId))
                lastFocusedId = 0;
        }

        /// <summary>지정한 입력란의 기록과 그 입력란에 예약된 명령을 제거한다.</summary>
        public static void Forget(int id)
        {
            histories.Remove(id);
            if (lastFocusedId == id)
                lastFocusedId = 0;
            TextShortcut.Disarm(id);
            TextNavigation.Disarm(id);
        }

        /// <summary>
        /// 지정한 입력란을 마지막 포커스 대상으로 기록한다.<br/>
        /// 다른 입력란에서 포커스가 옮겨왔다면 이전 입력란의 연속 입력 묶음을 닫는다.
        /// 이후 이전 입력란에 다시 포커스하고 입력하면 새 실행 취소 단계가 시작된다.
        /// </summary>
        public static void NoteFocus(int id)
        {
            if (id == 0 || id == lastFocusedId)
                return;

            CloseOpenGroup(lastFocusedId);
            lastFocusedId = id;
        }

        /// <summary>
        /// 현재 키보드 포커스를 확인하고 입력란을 벗어났다면 연속 입력 묶음을 닫는다.<br/>
        /// 추적 중인 다른 입력란으로 옮겼으면 <see cref="NoteFocus"/>에 위임한다.
        /// 키 이벤트에서 <see cref="GUIUtility.keyboardControl"/>이 0이면 일시적인 값으로 보고
        /// 직전 입력란을 유지하지만, 포인터 이벤트에서 0이면 실제 포커스 해제로 처리한다.
        /// </summary>
        public static void ReleaseFocusIfLeft()
        {
            int now = GUIUtility.keyboardControl;
            if (now != 0 && histories.ContainsKey(now))
            {
                NoteFocus(now);
                return;
            }

            if (lastFocusedId == 0 || now == lastFocusedId)
                return;
            // 키 이벤트에서 보고되는 일시적인 0을 실제 포커스 해제로 간주하지 않는다.
            // 여기서 마지막 ID를 지우면 다음 키 이벤트도 ID가 0일 때 명령을 입력란으로 전달할 수 없다.
            // 반대로 포인터 이벤트에서 0이 되었다면 사용자가 입력란 밖으로 포커스를 옮긴 것으로 처리한다.
            if (now == 0 && !IsPointer(Event.current))
                return;

            CloseOpenGroup(lastFocusedId);
            lastFocusedId = 0;
        }

        /// <summary>
        /// 실행 취소 또는 다시 실행 명령을 예약할 추적 중인 입력란 ID를 구한다.<br/>
        /// 현재 <see cref="GUIUtility.keyboardControl"/>이 <see cref="histories"/>에 없으면 대상이 아니며,
        /// 값이 0일 때만 마지막으로 확인한 <see cref="lastFocusedId"/>를 대신 사용한다.
        /// </summary>
        public static bool TryFocusedId(out int id)
        {
            id = GUIUtility.keyboardControl;
            if (id != 0 && histories.ContainsKey(id))
                return true;

            if (id == 0 && lastFocusedId != 0 && histories.ContainsKey(lastFocusedId))
            {
                id = lastFocusedId;
                return true;
            }

            id = 0;
            return false;
        }

        /// <summary>
        /// 포커스를 떠난 입력란의 연속 입력 묶음을 닫는다.
        /// <see cref="NoteFocus"/>와 <see cref="ReleaseFocusIfLeft"/>가 다음 편집을 새 단계로 만들 때 사용한다.
        /// </summary>
        private static void CloseOpenGroup(int id)
        {
            if (id == 0 || !histories.TryGetValue(id, out TextHistory history))
                return;

            history.CloseGroup();
        }

        /// <summary>현재 이벤트 또는 소비 전 이벤트가 포인터 입력인지 확인한다.</summary>
        private static bool IsPointer(Event current)
        {
            if (current == null)
                return false;

            return IsPointer(current.type) || IsPointer(current.rawType);
        }

        /// <summary>포커스 해제로 취급할 마우스 누름, 놓음 또는 드래그 이벤트인지 확인한다.</summary>
        private static bool IsPointer(EventType type)
        {
            return type == EventType.MouseDown
                || type == EventType.MouseUp
                || type == EventType.MouseDrag;
        }

        /// <summary>
        /// 현재 <see cref="Find.WindowStack"/>에서 지정한 ID의 열린 윈도우를 찾는다.
        /// <see cref="Prune"/>이 닫힌 윈도우에 속한 기록을 판별할 때 사용한다.
        /// </summary>
        private static bool IsWindowOpen(int windowId)
        {
            WindowStack stack = Find.WindowStack;
            if (stack == null)
                return false;

            foreach (Window window in stack.Windows)
            {
                if (window != null && window.ID == windowId)
                    return window.IsOpen;
            }

            return false;
        }

        /// <summary>신규 기록의 커서 또는 선택 위치를 문자열 범위 안으로 제한한다.</summary>
        private static int Clamp(string text, int index)
        {
            if (string.IsNullOrEmpty(text) || index < 0)
                return 0;
            if (index > text.Length)
                return text.Length;
            return index;
        }
    }
}
