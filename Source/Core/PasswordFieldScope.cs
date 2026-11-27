using Verse;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>
    /// <see cref="UnityEngine.GUI.PasswordField"/> 호출이 중첩된 깊이를 추적한다.<br/>
    /// PasswordField 내부에서 호출되는 일반 텍스트 필드를 기록 대상에서 제외하기 위해 사용한다.<br/>
    /// 패치된 PasswordField 오버로드가 서로를 호출하면 추적 범위도 중첩되므로,<br/>
    /// 단순한 플래그 대신 깊이를 사용하여 가장 바깥 호출이 끝날 때까지 범위를 유지한다.<br/>
    /// Unity는 한 프레임에도 Layout, 입력, Repaint 이벤트마다 <see cref="Root.OnGUI"/>를 호출하므로,
    /// <see cref="OnGUIScope.Begin"/>과 <see cref="OnGUIScope.End"/>은 호출 불균형으로 남은 깊이가
    /// 다음 <see cref="Root.OnGUI"/> 호출에 영향을 주지 않도록 <see cref="Reset"/>을 호출한다.
    /// </summary>
    internal static class PasswordFieldScope
    {
        private static int depth;

        /// <summary>현재 PasswordField 호출 범위 안에 있는지 나타낸다.</summary>
        public static bool IsDrawing => depth > 0;

        /// <summary>PasswordField 호출의 중첩 깊이를 한 단계 늘린다.</summary>
        public static void Begin() => depth++;

        /// <summary>
        /// PasswordField 호출의 중첩 깊이를 한 단계 줄인다.<br/>
        /// 정상적인 <see cref="Patch.Patch_GUI_PasswordField"/> Harmony Prefix/Finalizer 호출 쌍에서는 깊이가 항상 1 이상이며,
        /// 조건 검사는 예상치 못한 호출 불균형에도 음수가 되지 않게 하는 방어 코드다.
        /// </summary>
        public static void End()
        {
            if (depth > 0) depth--;
        }

        /// <summary>추적 중인 PasswordField 호출 깊이를 0으로 초기화한다.</summary>
        public static void Reset() => depth = 0;
    }
}
