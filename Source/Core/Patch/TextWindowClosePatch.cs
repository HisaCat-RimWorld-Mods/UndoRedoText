using HarmonyLib;
using Verse;

namespace HisaCat.UndoRedoText.Core.Patch
{
    /// <summary>
    /// <see cref="Window.Close"/> 직전에 해당 윈도우가 소유한 모든 텍스트 입력 기록과 예약 명령을 제거한다.<br/>
    /// <see cref="TextHistories.Prune"/>도 Repaint에서 닫힌 윈도우를 정리하지만,
    /// 이 패치는 닫기 본문이 실행되기 전에 수명을 명시적으로 끝낸다.
    /// </summary>
    [HarmonyPatch(typeof(Window), nameof(Window.Close))]
    internal static class TextWindowClosePatch
    {
        /// <summary>
        /// 원본 <see cref="Window.Close"/>가 윈도우 상태를 바꾸기 전에
        /// <see cref="TextHistories.ClearWindow"/>가 <see cref="Window.ID"/>와 일치하는 기록을 제거하게 한다.
        /// </summary>
        [HarmonyPrefix]
        private static void Prefix(Window __instance) => TextHistories.ClearWindow(__instance);
    }
}
