using RimWorld;
using UnityEngine;
using Verse;

namespace HisaCat.UndoRedoText.Settings
{
    public class UndoRedoTextSettings : ModSettings
    {
        /// <summary>입력란마다 실행 취소/다시 실행 스택에 남길 수 있는 단계 수의 최솟값.</summary>
        public const int MaxSnapshotsMin = 100;

        /// <summary>입력란마다 실행 취소/다시 실행 스택에 남길 수 있는 단계 수의 최댓값.</summary>
        public const int MaxSnapshotsMax = 1000;

        /// <summary>Ctrl/Command+Z 실행 취소 단축키 설정과 읽기 전용 접근자.</summary>
        public ConfigValue<bool> enableUndo = new(true);
        public bool EnableUndo => enableUndo.value;

        /// <summary>Ctrl/Command+Y 다시 실행 단축키 설정과 읽기 전용 접근자.</summary>
        public ConfigValue<bool> enableRedo = new(true);
        public bool EnableRedo => enableRedo.value;

        /// <summary>Ctrl/Command+Shift+Z 다시 실행 단축키 설정과 읽기 전용 접근자.</summary>
        public ConfigValue<bool> enableRedoShift = new(true);
        public bool EnableRedoShift => enableRedoShift.value;

        /// <summary>
        /// Ctrl/Command(+Shift)+Home/End로 문서 맨앞/맨끝 이동 및 선택 단축키 설정과 읽기 전용 접근자.
        /// </summary>
        public ConfigValue<bool> enableCtrlHomeEnd = new(true);
        public bool EnableCtrlHomeEnd => enableCtrlHomeEnd.value;

        /// <summary>
        /// 입력란마다 실행 취소와 다시 실행 스택에 각각 남기는 단계 수 상한.
        /// 저장값이 범위를 벗어나면 <see cref="MaxSnapshots"/>가 보정한다.
        /// </summary>
        public ConfigValue<int> maxSnapshots = new(100);

        /// <summary>설정 범위를 적용한 스냅샷 상한. 실행 취소와 다시 실행 스택에 각각 적용된다.</summary>
        public int MaxSnapshots => Mathf.Clamp(this.maxSnapshots.value, MaxSnapshotsMin, MaxSnapshotsMax);

        /// <summary>게임이 덮어쓴 이전 텍스트를 실행 취소 스택에 남길지에 대한 설정과 읽기 전용 접근자.</summary>
        public ConfigValue<bool> enableUndoReplaced = new(false);
        public bool EnableUndoReplaced => enableUndoReplaced.value;

        public class ConfigValue<T>
        {
            public T value;
            public readonly T defaultValue;
            public ConfigValue(T defaultValue)
            {
                this.value = defaultValue;
                this.defaultValue = defaultValue;
            }

            public void ResetToDefault() => this.value = this.defaultValue;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref this.enableUndo.value, nameof(this.enableUndo), this.enableUndo.defaultValue);
            Scribe_Values.Look(ref this.enableRedo.value, nameof(this.enableRedo), this.enableRedo.defaultValue);
            Scribe_Values.Look(ref this.enableRedoShift.value, nameof(this.enableRedoShift), this.enableRedoShift.defaultValue);
            Scribe_Values.Look(ref this.enableCtrlHomeEnd.value, nameof(this.enableCtrlHomeEnd), this.enableCtrlHomeEnd.defaultValue);
            Scribe_Values.Look(ref this.maxSnapshots.value, nameof(this.maxSnapshots), this.maxSnapshots.defaultValue);
            Scribe_Values.Look(ref this.enableUndoReplaced.value, nameof(this.enableUndoReplaced), this.enableUndoReplaced.defaultValue);

            // 설정 파일을 불러온 직후, MaxSnapshots 값을 유효 범위로 다시 지정.
            if (Scribe.mode == LoadSaveMode.LoadingVars) this.maxSnapshots.value = this.MaxSnapshots;

            base.ExposeData();
        }

        public void ResetToDefaults()
        {
            this.enableUndo.ResetToDefault();
            this.enableRedo.ResetToDefault();
            this.enableRedoShift.ResetToDefault();
            this.enableCtrlHomeEnd.ResetToDefault();
            this.maxSnapshots.ResetToDefault();
            this.enableUndoReplaced.ResetToDefault();
        }

        private static UndoRedoTextSettings _instance;

        public static UndoRedoTextSettings Instance
            => _instance ??= LoadedModManager.GetMod<UndoRedoTextMod>().GetSettings<UndoRedoTextSettings>();
    }

    public class UndoRedoTextMod : Mod
    {
        private readonly UndoRedoTextSettings settings;

        public UndoRedoTextMod(ModContentPack content) : base(content)
            => this.settings = this.GetSettings<UndoRedoTextSettings>();

        public override string SettingsCategory() => KeyedKeys.UndoRedoText.Translate();

        private static readonly Color HintTextColor = FromHtmlString("#FFBF73");

        /// <summary>OSX에서 단축키 라벨에 Ctrl 대신 Command를 표시하기 위한 플래그</summary>
        private static bool UseCommandLabels => Application.platform == RuntimePlatform.OSXPlayer;

        private static Color FromHtmlString(string htmlString)
        {
            if (ColorUtility.TryParseHtmlString(htmlString, out Color color))
                return color;

            Logger.Error("Failed to parse HTML string: " + htmlString);
            return Color.white;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new();
            listing.Begin(inRect);
            {
                listing.Label(KeyedKeys.Settings.Shortcuts.Translate());

                string undoKey = UseCommandLabels ? KeyedKeys.Settings.UndoCommand : KeyedKeys.Settings.UndoCtrl;
                string redoKey = UseCommandLabels ? KeyedKeys.Settings.RedoCommand : KeyedKeys.Settings.RedoCtrl;
                string redoShiftKey = UseCommandLabels ? KeyedKeys.Settings.RedoShiftCommand : KeyedKeys.Settings.RedoShiftCtrl;
                string homeEndKey = UseCommandLabels ? KeyedKeys.Settings.CtrlHomeEndCommand : KeyedKeys.Settings.CtrlHomeEndCtrl;

                listing.CheckboxLabeled(undoKey.Translate(), ref this.settings.enableUndo.value);
                listing.CheckboxLabeled(redoKey.Translate(), ref this.settings.enableRedo.value);
                listing.CheckboxLabeled(redoShiftKey.Translate(), ref this.settings.enableRedoShift.value);
                listing.CheckboxLabeled(homeEndKey.Translate(), ref this.settings.enableCtrlHomeEnd.value);
                DrawDescription(listing, KeyedKeys.Settings.ConsumeHint.Translate(), HintTextColor);
                listing.Gap();

                listing.Label(KeyedKeys.Settings.MaxSnapshots.Translate(this.settings.MaxSnapshots));
                this.settings.maxSnapshots.value = Mathf.RoundToInt(
                    listing.Slider(this.settings.MaxSnapshots, UndoRedoTextSettings.MaxSnapshotsMin, UndoRedoTextSettings.MaxSnapshotsMax));
                DrawDescription(listing, KeyedKeys.Settings.MaxSnapshotsHint.Translate(
                    UndoRedoTextSettings.MaxSnapshotsMin,
                    UndoRedoTextSettings.MaxSnapshotsMax), HintTextColor);
                listing.Gap();

                listing.CheckboxLabeled(KeyedKeys.Settings.UndoReplaced.Translate(), ref this.settings.enableUndoReplaced.value);
                DrawDescription(listing, KeyedKeys.Settings.UndoReplacedHint.Translate(), HintTextColor);
                listing.Gap();

                if (listing.ButtonText(KeyedKeys.Settings.ResetToDefaults.Translate()))
                    this.settings.ResetToDefaults();
            }
            listing.End();

            base.DoSettingsWindowContents(inRect);
        }

        private static void DrawDescription(Listing_Standard listing, string text, Color? color = null)
        {
            GameFont previousFont = Text.Font;
            Color previousColor = GUI.color;
            Text.Font = GameFont.Tiny;
            GUI.color = color ?? Color.gray;
            listing.Label(text);
            Text.Font = previousFont;
            GUI.color = previousColor;
            listing.Gap(4f);
        }
    }
}
