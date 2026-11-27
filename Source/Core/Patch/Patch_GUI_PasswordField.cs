using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HisaCat.UndoRedoText.Core.Patch
{
    /// <summary>
    /// 모든 <see cref="GUI.PasswordField"/> 오버로드의 호출 범위를 추적한다.<br/>
    /// PasswordField의 내부 텍스트 필드에는 이벤트에 따라 실제 값 대신 마스크 문자열이 전달될 수 있어,
    /// 관찰한 문자열을 실제 편집 내용으로 신뢰할 수 없다.<br/>
    /// 따라서 현재로서는 해당 범위에서 처리되는 텍스트 필드를 실행 취소 기록 대상에서 제외한다.
    /// </summary>
    [HarmonyPatch]
    internal static class Patch_GUI_PasswordField
    {
        /// <summary>
        /// <see cref="GUI"/>에 선언된 모든 <c>PasswordField</c> 오버로드를 찾아 패치 대상으로 반환한다.
        /// 오버로드가 서로를 호출해도 각각의 Prefix/Finalizer가 깊이를 증감하므로
        /// <see cref="PasswordFieldScope.IsDrawing"/>은 가장 바깥 호출이 끝날 때까지 유지된다.
        /// </summary>
        [HarmonyTargetMethod]
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(GUI)))
            {
                if (method.Name == nameof(GUI.PasswordField))
                    yield return method;
            }
        }

        /// <summary>
        /// PasswordField 호출 깊이를 늘린다. 내부에서 <c>GUI.DoTextField</c> 또는
        /// <c>GUI.TextFieldImpl</c>이 호출되면 <see cref="TextFieldScope.Begin"/>이
        /// <see cref="PasswordFieldScope.IsDrawing"/>을 확인하여 기록을 건너뛴다.
        /// </summary>
        [HarmonyPrefix]
        private static void Prefix() => PasswordFieldScope.Begin();

        /// <summary>
        /// 원본 PasswordField에서 예외가 발생해도 호출 깊이를 줄일 수 있도록 Postfix 대신 Finalizer를 사용한다.
        /// <see cref="PasswordFieldScope.End"/>는 예상치 못한 호출 불균형에도 깊이가 음수가 되지 않게 방어한다.
        /// </summary>
        [HarmonyFinalizer]
        private static void Finalizer() => PasswordFieldScope.End();
    }
}
