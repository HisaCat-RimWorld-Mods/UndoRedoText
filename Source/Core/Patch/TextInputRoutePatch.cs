using HarmonyLib;
using Verse;

namespace HisaCat.UndoRedoText.Core.Patch
{
    /// <summary>
    /// <see cref="Root.OnGUI"/>의 Harmony Prefix와 Finalizer를
    /// <see cref="OnGUIScope.Begin"/>과 <see cref="OnGUIScope.End"/>에 연결한다.<br/>
    /// Unity가 한 프레임의 Layout, 입력, Repaint마다 호출하는 <see cref="Root.OnGUI"/>를 경계로
    /// PasswordField 깊이와 단축키 예약을 초기화/정리하고, Repaint에서는 오래된 기록도 제거한다.
    /// </summary>
    [HarmonyPatch(typeof(Root), nameof(Root.OnGUI))]
    internal static class TextInputRoutePatch
    {
        /// <summary>
        /// 윈도우와 텍스트 필드가 그려지기 전에 <see cref="OnGUIScope.Begin"/>을 호출하여
        /// PasswordField 깊이를 초기화하고 포커스된 입력란의 Undo/Redo 명령을 예약한다.
        /// 반환값이 없으므로 원본 <see cref="Root.OnGUI"/>는 항상 실행된다.
        /// </summary>
        [HarmonyPrefix]
        private static void Prefix() => OnGUIScope.Begin();

        /// <summary>
        /// 원본 <see cref="Root.OnGUI"/>에서 예외가 발생해도 <see cref="OnGUIScope.End"/>가
        /// 포커스, PasswordField 깊이, 단축키 예약을 정리하고 <see cref="TextHistories.Prune"/>을
        /// 호출하도록 Postfix 대신 Finalizer를 사용한다.
        /// </summary>
        [HarmonyFinalizer]
        private static void Finalizer() => OnGUIScope.End();
    }
}
