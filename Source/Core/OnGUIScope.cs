using UnityEngine;
using Verse;

namespace HisaCat.UndoRedoText.Core
{
    /// <summary>
    /// <see cref="Root.OnGUI"/>의 각 호출 전후에 텍스트 입력 처리 상태를 초기화하고 정리한다.<br/>
    /// Unity IMGUI는 한 프레임에서도 Layout, 입력, Repaint 이벤트마다<br/>
    /// <see cref="Root.OnGUI"/>를 호출하므로, 상태는 개별 호출을 단위로 관리한다.
    /// </summary>
    internal static class OnGUIScope
    {
        /// <summary>
        /// <see cref="Root.OnGUI"/> 진입 시 호출되어 호출별 임시 상태를 초기화한다.<br/>
        /// 텍스트 입력란은 윈도우를 그리는 중 <see cref="Patch.Patch_GUI_DoTextField"/>에서 키를 처리하므로,
        /// 그 시점까지 기다리면 게임의 화면 단축키와 같은 키를 함께 처리할 수 있다.<br/>
        /// 추적 중인 입력란에 포커스가 있으면 <see cref="TextShortcut.Arm"/> 또는
        /// <see cref="TextNavigation.Arm"/>이 가능한 한 이른 <see cref="Root.OnGUI"/> Prefix에서
        /// 이벤트를 소비하고 입력란에 적용할 명령을 예약한다.
        /// 소비한 키는 <see cref="Patch.Patch_KeyBindingDef_JustPressed"/>도 확인하여
        /// <see cref="KeyBindingDef.JustPressed"/> 기반 게임 단축키를 같은 프레임에 차단한다.
        /// </summary>
        public static void Begin()
        {
            // 이전 Root.OnGUI 호출에서 Finalizer까지 도달하지 못했거나 회수되지 않은 호출별 상태를 지운다.
            PasswordFieldScope.Reset();
            TextShortcut.ClearArm();
            TextNavigation.ClearArm();

            // 설정에서 비활성화한 조합과 Alt가 포함된 조합은 예약하지 않고 게임에 그대로 전달한다.
            Event current = Event.current;
            // 일반 GUI 컨트롤이 아니라 TextHistories가 추적 중인 입력란에 포커스가 있을 때만 예약한다.
            if (TextHistories.TryFocusedId(out int id) == false)
                return;

            if (TextShortcut.TryMatch(current, out TextCommand command))
            {
                TextShortcut.Arm(current, id, command);
                return;
            }

            if (TextNavigation.TryMatch(current, out TextNavCommand nav))
                TextNavigation.Arm(current, id, nav);
        }

        /// <summary>
        /// <see cref="Root.OnGUI"/> Harmony Finalizer에서 포커스와 호출별 임시 상태를 정리한다.<br/>
        /// <see cref="TextHistories.Prune"/>은 내부에서 Repaint 이벤트일 때만 닫힌 윈도우와
        /// 이번 프레임에 그려지지 않은 비포커스 기록을 제거한다.
        /// 원본 <see cref="Root.OnGUI"/>에서 예외가 발생해도 이 메서드는 호출된다.
        /// </summary>
        public static void End()
        {
            // 포인터 입력으로 포커스를 떠났다면 이전 입력란의 연속 타이핑 묶음을 닫는다.
            TextHistories.ReleaseFocusIfLeft();
            // PasswordFieldPatch Finalizer 불균형과 회수되지 않은 단축키 예약이 다음 호출로 새지 않게 한다.
            PasswordFieldScope.Reset();
            TextShortcut.ClearArm();
            TextNavigation.ClearArm();
            // 모든 OnGUI 호출에서 호출하지만 실제 수명 정리는 Repaint에서만 수행한다.
            TextHistories.Prune();
        }
    }
}
