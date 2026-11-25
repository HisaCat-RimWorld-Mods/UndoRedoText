using HarmonyLib;
using UnityEngine;
using Verse;

namespace HisaCat.UndoRedoText.Core.Patch
{
    /// <summary>
    /// 텍스트 입력란이 소비한 단축키 (Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z)와 같은 키에 지정된 게임 단축키를 차단한다.<br/>
    /// <see cref="Event.Use()"/>는 <see cref="Input.GetKeyDown(KeyCode)"/>의 결과를 바꾸지 않으므로,
    /// <see cref="KeyBindingDef.JustPressed"/>가 참이어도 해당 키가 이번 프레임에
    /// 실행 취소 또는 다시 실행으로 소비되었다면 결과를 거짓으로 변경한다.
    /// </summary>
    [HarmonyPatch(typeof(KeyBindingDef), nameof(KeyBindingDef.JustPressed), MethodType.Getter)]
    internal static class Patch_KeyBindingDef_JustPressed
    {
        /// <summary>
        /// 원본 getter가 이미 참을 반환한 키 바인딩만 검사한다.
        /// 주/보조 키 중 하나가 <see cref="TextShortcut"/>에 의해 같은 프레임에 소비되었다면
        /// Harmony의 <paramref name="__result"/>를 거짓으로 바꿔 게임 동작을 막는다.
        /// </summary>
        [HarmonyPostfix]
        private static void Postfix(KeyBindingDef __instance, ref bool __result)
        {
            // 원본이 눌리지 않았다고 판정했거나 Harmony가 인스턴스를 주지 못했다면 바꿀 결과가 없다.
            if (!__result || __instance == null)
                return;

            // 키 설정이 아직 로드되지 않았거나 이 정의의 바인딩이 없으면 게임의 원래 결과를 유지한다.
            KeyPrefsData prefs = KeyPrefs.KeyPrefsData;
            if (prefs?.keyPrefs == null || !prefs.keyPrefs.TryGetValue(__instance, out KeyBindingData data))
                return;

            // TextShortcut.ConsumedKey는 키와 Time.frameCount가 모두 일치할 때만 참이므로
            // 이전 프레임에 소비한 키나 다른 키 바인딩에는 영향을 주지 않는다.
            if (TextShortcut.ConsumedKey(data.keyBindingA) || TextShortcut.ConsumedKey(data.keyBindingB))
                __result = false;
        }
    }
}
