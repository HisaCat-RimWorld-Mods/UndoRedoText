using System.Collections.Generic;
using HisaCat.UndoRedoText.Settings;
using UnityEngine;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>입력란 하나의 현재 편집 상태와 실행 취소, 다시 실행 스택을 관리한다.</summary>
    internal sealed class TextHistory
    {
        /// <summary>연속 입력을 한 단계로 묶을 때 구분하는 변경 종류.</summary>
        private enum ChangeKind
        {
            None,
            /// <summary>일반 글자 입력. 공백과는 다른 묶음이다.</summary>
            Typing,
            /// <summary>공백 입력. 글자 입력과는 다른 묶음이다.</summary>
            Spacing,
            Deleting,
        }

        /// <summary>텍스트와 커서, 선택 위치를 함께 보존하는 실행 취소 단위.</summary>
        private readonly struct Snapshot
        {
            public readonly string Text;
            public readonly int Cursor;
            public readonly int Select;

            public Snapshot(string text, int cursor, int select)
            {
                this.Text = text ?? "";
                this.Cursor = cursor;
                this.Select = select;
            }

            public bool Same(Snapshot other)
            {
                return this.Text == other.Text && this.Cursor == other.Cursor && this.Select == other.Select;
            }
        }

        /// <summary>현재 기록이 기준으로 삼는 텍스트 필드 문자열.</summary>
        public string Text = "";

        /// <summary>현재 기록의 커서 위치.</summary>
        public int Cursor;

        /// <summary>현재 기록의 선택 기준점. <see cref="Cursor"/>와 함께 선택 범위를 나타낸다.</summary>
        public int Select;

        /// <summary>이어지는 입력을 한 단계로 묶을 때, 지금 열린 묶음의 종류.</summary>
        private ChangeKind openKind;

        /// <summary>
        /// 이 입력란이 마지막으로 그려진 프레임.
        /// <see cref="TextHistories.Prepare"/>와 <see cref="TextFieldScope.End"/>가 갱신하고
        /// <see cref="TextHistories.Prune"/>이 화면에서 사라진 비포커스 기록을 정리할 때 사용한다.
        /// </summary>
        public int LastSeenFrame;

        /// <summary><see cref="TextHistories.ClearWindow"/>가 소유 윈도우를 찾을 때 사용할 ID.</summary>
        public int WindowId;

        /// <summary>RimWorld <see cref="Verse.Window"/>가 이 기록의 소유자로 확인되었는지 나타낸다.</summary>
        public bool HasWindow;
        private readonly List<Snapshot> undo = new();
        private readonly List<Snapshot> redo = new();

        /// <summary>
        /// Undo/Redo 명령 적용 후 원본 텍스트 필드가 확정한 문자열과 커서/선택 위치를 반영한다.<br/>
        /// <see cref="Observe"/>와 달리 스택을 바꾸거나 새 단계를 만들지 않고,
        /// 진행 중인 입력 묶음을 닫아 다음 사용자 편집이 새 단계에서 시작되게 한다.
        /// </summary>
        public void Commit(string text, int cursor, int select, bool cursorKnown)
        {
            this.Text = text;
            this.Cursor = Clamp(text, cursorKnown ? cursor : this.Cursor);
            this.Select = Clamp(text, cursorKnown ? select : this.Select);
            this.openKind = ChangeKind.None;
        }

        /// <summary>
        /// 게임 등 외부에서 바꾼 문자열을 현재 상태로 채택한다.<br/>
        /// <see cref="UndoRedoTextSettings.EnableUndoReplaced"/>가 켜져 있으면 교체 직전 상태를
        /// 실행 취소 단계로 남기고, 꺼져 있으면 기존 실행 취소 기록을 제거한다.
        /// 어느 경우에도 새 외부 값에서 이전 분기로 다시 실행할 수 없으므로 다시 실행 기록은 제거한다.
        /// </summary>
        public void AdoptExternal(string text, int cursor, int select)
        {
            if (UndoRedoTextSettings.Instance.EnableUndoReplaced)
                Push(this.undo, Capture());
            else
                this.undo.Clear();

            this.redo.Clear();
            this.openKind = ChangeKind.None;
            this.Text = text ?? "";
            this.Cursor = Clamp(this.Text, cursor);
            this.Select = Clamp(this.Text, select);
        }

        /// <summary>
        /// 실행 취소에서는 현재 상태를 다시 실행 스택으로, 다시 실행에서는 실행 취소 스택으로 옮긴 뒤
        /// 대상 스택의 마지막 Snapshot을 현재 텍스트, 커서, 선택 상태로 채택한다.
        /// </summary>
        public bool TryApply(TextCommand command)
        {
            List<Snapshot> from = command == TextCommand.Undo ? this.undo : this.redo;
            List<Snapshot> to = command == TextCommand.Undo ? this.redo : this.undo;
            if (from.Count == 0)
                return false;

            Push(to, Capture());
            Snapshot restored = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Adopt(restored);
            return true;
        }

        /// <summary>
        /// 텍스트 필드 처리 결과를 관찰하여 실행 취소 단계를 만든다.<br/>
        /// 연속된 글자 입력, 연속된 공백 입력, 연속된 삭제는 각각 따로 한 단계로 묶는다.
        /// 글자 묶음과 공백 묶음은 서로 이어지지 않는다.<br/>
        /// 줄바꿈, 탭, 붙여넣기, 잘라내기 및 커서/선택 이동은 묶음을 끊는다.<br/>
        /// 문자열이 같고 커서나 선택만 바뀌면 Snapshot을 추가하지 않고 위치만 갱신한다.
        /// </summary>
        public void Observe(string text, int cursor, int select, bool cursorKnown)
        {
            if (this.Text == text)
            {
                if (!cursorKnown || (cursor == this.Cursor && select == this.Select))
                    return;

                this.openKind = ChangeKind.None;
                this.Cursor = Clamp(text, cursor);
                this.Select = Clamp(text, select);
                return;
            }

            Classify(this.Text, text, out ChangeKind kind, out bool continues, out int index);
            // 글자/공백 삽입은 커서 위치에서 이어질 때만 같은 묶음으로 본다.
            bool insertKind = kind == ChangeKind.Typing || kind == ChangeKind.Spacing;
            bool coalesce = continues
                && this.openKind == kind
                && (insertKind == false || index == this.Cursor);

            if (!coalesce)
            {
                Push(this.undo, Capture());
                this.redo.Clear();
                this.openKind = kind;
            }
            else
            {
                this.redo.Clear();
            }

            this.Text = text;
            this.Cursor = Clamp(text, cursor);
            this.Select = Clamp(text, select);
        }

        /// <summary>
        /// 진행 중인 연속 입력 묶음을 닫아 다음 변경부터 새 단계가 되게 한다.
        /// 묶음 종류만 초기화하고 스냅샷은 추가하지 않으므로, 이 호출 자체는 실행 취소 단계를 만들지 않는다.
        /// </summary>
        public void CloseGroup() => this.openKind = ChangeKind.None;

        /// <summary>현재 문자열과 커서/선택 위치를 스택에 넣을 Snapshot으로 만든다.</summary>
        private Snapshot Capture() => new(this.Text, this.Cursor, this.Select);

        /// <summary>스택에서 꺼낸 Snapshot을 현재 상태로 채택하고 연속 입력 묶음을 닫는다.</summary>
        private void Adopt(Snapshot snapshot)
        {
            this.Text = snapshot.Text;
            this.Cursor = Clamp(snapshot.Text, snapshot.Cursor);
            this.Select = Clamp(snapshot.Text, snapshot.Select);
            this.openKind = ChangeKind.None;
        }

        /// <summary>
        /// 변경 전후 문자열의 공통 접두사와 접미사를 제외하여 문자 입력 또는 삭제를 판별한다.
        /// 일반 공백은 <see cref="ChangeKind.Spacing"/>으로, 그 외 한 글자 삽입은
        /// <see cref="ChangeKind.Typing"/>으로 나누어 서로 다른 묶음이 되게 한다.<br/>
        /// 붙여넣기, 잘라내기, 줄바꿈, 탭 입력은 연속 묶음에서 제외한다.<br/>
        /// 한 글자 삽입과 삭제가 동시에 일어난 치환은 Typing/Spacing으로 분류하되 연속으로 표시하지 않아
        /// <see cref="Observe"/>가 독립된 실행 취소 단계를 만들게 한다.
        /// </summary>
        private static void Classify(string before, string after, out ChangeKind kind, out bool continues, out int index)
        {
            kind = ChangeKind.None;
            continues = false;
            index = 0;
            Event current = Event.current;
            if (IsClipboardCommand(current))
                return;

            int prefix = 0;
            int limit = before.Length < after.Length ? before.Length : after.Length;
            while (prefix < limit && before[prefix] == after[prefix])
                prefix++;

            int suffix = 0;
            int suffixLimit = limit - prefix;
            while (suffix < suffixLimit
                && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
            {
                suffix++;
            }

            int deleted = before.Length - prefix - suffix;
            int inserted = after.Length - prefix - suffix;
            index = prefix;
            if (deleted < 0 || inserted < 0)
                return;

            if (inserted == 1 && deleted == 0)
            {
                char added = after[prefix];
                if (IsLineBreakOrTab(added))
                    return;

                kind = IsSpace(added) ? ChangeKind.Spacing : ChangeKind.Typing;
                continues = true;
                return;
            }

            if (inserted == 0 && deleted > 0)
            {
                kind = ChangeKind.Deleting;
                continues = true;
                return;
            }

            if (inserted == 1 && IsLineBreakOrTab(after[prefix]) == false)
                kind = IsSpace(after[prefix]) ? ChangeKind.Spacing : ChangeKind.Typing;
        }

        /// <summary>Ctrl/Command+V 또는 X인지 확인한다. 붙여넣기와 잘라내기는 연속 입력으로 묶지 않는다.</summary>
        private static bool IsClipboardCommand(Event current)
        {
            if (current == null || (!current.control && !current.command) || current.alt)
                return false;

            return current.keyCode == KeyCode.V || current.keyCode == KeyCode.X;
        }

        /// <summary>일반 공백 문자인지 확인한다. 글자 묶음과 분리된 Spacing 묶음에 사용한다.</summary>
        private static bool IsSpace(char value) => value == ' ';

        /// <summary>연속 입력 묶음을 끊는 줄바꿈 또는 탭인지 확인한다.</summary>
        private static bool IsLineBreakOrTab(char value)
        {
            return value == '\n' || value == '\r' || value == '\t';
        }

        /// <summary>
        /// 직전 단계와 같으면 넣지 않는다.
        /// 설정상 상한을 넘으면 가장 오래된 단계부터 버린다.
        /// </summary>
        private static void Push(List<Snapshot> stack, Snapshot snapshot)
        {
            if (stack.Count > 0 && stack[stack.Count - 1].Same(snapshot))
                return;

            stack.Add(snapshot);
            int max = UndoRedoTextSettings.Instance.MaxSnapshots;
            while (stack.Count > max)
                stack.RemoveAt(0);
        }

        /// <summary>커서 또는 선택 위치를 문자열 범위 안으로 제한한다.</summary>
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
