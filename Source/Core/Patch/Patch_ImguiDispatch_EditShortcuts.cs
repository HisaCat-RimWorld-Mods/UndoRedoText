#if RIMWORLD_1_7_OR_NEWER
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HisaCat.UndoRedoText.Core.Patch
{
    /// <summary>
    /// RimWorld 1.7에서 텍스트 포커스 중 Ctrl/Command+Z/Y KeyDown이 IMGUI로 전달되게 한다.<br/>
    /// Waylith <c>RimWorldWaylith.Imgui.ImguiDispatch.DispatchKeyboard</c>는
    /// <c>TextFocus.CapturesText</c>일 때 Ctrl 단축키를 정적 배열 <c>EditShortcutKeys</c>에만 보낸다.
    /// 게임 기본값은 A/C/V/X뿐이라 Z/Y는 <c>EventType.KeyDown</c>이 만들어지지 않고,
    /// <see cref="TextShortcut"/>/<see cref="OnGUIScope"/>까지 입력이 도달하지 않는다.
    /// 인게임에서 배열에 Z/Y를 넣으면 실행 취소가 되고 빼면 안 되는 것으로 확인했다.
    /// 1.4~1.6에는 이 디스패처가 없다.<br/>
    /// 같은 메서드는 EditShortcutKeys 분기를 Control 수정자로만 열므로,
    /// macOS Command(+Shift)+Z/Y를 위해 Command가 있으면 Control도 켠다.<br/>
    /// 참고: <c>ImguiDispatch</c> 정적 생성자의 <c>EditShortcutKeys</c>,
    /// <c>DispatchKeyboard</c>의 EditShortcutKeys 루프와
    /// <c>!TextFocus.CapturesText</c>일 때만 도는 GameKeys(Z/Y 포함) 분기.
    /// </summary>
    [HarmonyPatch]
    internal static class Patch_ImguiDispatch_EditShortcuts
    {
        private static Type imguiDispatchType;

        /// <summary>
        /// <c>EditShortcutKeys</c>에 Z/Y를 보강한 뒤 <c>DispatchKeyboard</c> Prefix 적용 여부를 결정한다.
        /// </summary>
        [HarmonyPrepare]
        private static bool Prepare()
        {
            imguiDispatchType = AccessTools.TypeByName("RimWorldWaylith.Imgui.ImguiDispatch");
            if (imguiDispatchType == null)
            {
                Logger.Error("Could not find ImguiDispatch. Ctrl+Z/Y will not reach text fields on RimWorld 1.7.");
                return false;
            }

            if (EnsureUndoRedoShortcutKeys() == false)
            {
                Logger.Error("Could not extend EditShortcutKeys with Z/Y. Ctrl+Z/Y will not reach text fields on RimWorld 1.7.");
                return false;
            }

            if (AccessTools.Method(imguiDispatchType, "DispatchKeyboard") == null)
            {
                Logger.Error("Could not find ImguiDispatch.DispatchKeyboard. Command+Z/Y may not reach text fields on macOS.");
                return false;
            }

            Logger.Message("RimWorld 1.7 text edit shortcuts now include Z/Y for undo and redo.");
            return true;
        }

        /// <summary><see cref="Prepare"/>에서 확인한 <c>DispatchKeyboard</c>를 패치 대상으로 반환한다.</summary>
        [HarmonyTargetMethod]
        private static MethodBase TargetMethod()
            => AccessTools.Method(imguiDispatchType, "DispatchKeyboard");

        /// <summary>
        /// EditShortcutKeys 전달이 Control만 보므로, Command가 있으면 Control도 켠다.
        /// </summary>
        [HarmonyPrefix]
        private static void Prefix(ref EventModifiers mods)
        {
            if ((mods & EventModifiers.Command) != 0)
                mods |= EventModifiers.Control;
        }

        /// <summary>
        /// 정적 <c>EditShortcutKeys</c>에 Z와 Y가 없으면 추가한다.
        /// </summary>
        private static bool EnsureUndoRedoShortcutKeys()
        {
            FieldInfo field = AccessTools.Field(imguiDispatchType, "EditShortcutKeys");
            if (field == null || field.IsStatic == false)
                return false;

            if (field.GetValue(null) is not KeyCode[] current || current.Length == 0)
                return false;

            bool hasZ = false;
            bool hasY = false;
            for (int i = 0; i < current.Length; i++)
            {
                if (current[i] == KeyCode.Z)
                    hasZ = true;
                else if (current[i] == KeyCode.Y)
                    hasY = true;
            }

            if (hasZ && hasY)
                return true;

            var expanded = new KeyCode[current.Length + (hasZ ? 0 : 1) + (hasY ? 0 : 1)];
            Array.Copy(current, expanded, current.Length);
            int next = current.Length;
            if (hasZ == false)
                expanded[next++] = KeyCode.Z;
            if (hasY == false)
                expanded[next] = KeyCode.Y;

            field.SetValue(null, expanded);
            return true;
        }
    }
}
#endif
