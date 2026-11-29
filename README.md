# Undo Redo Text

[English](./README.md) | [한국어](./README.ko.md)

Adds undo and redo to RimWorld text fields.

Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z, and Ctrl+Home/End (with optional Shift) can each be enabled or disabled in the mod settings.
On macOS, use the Command (⌘) key instead of Ctrl.
History is kept separately for each editable text field, and only while that field is shown on screen.

## Shortcuts

| Action                       | Shortcut                         | Default |
| ---------------------------- | -------------------------------- | ------- |
| Undo                         | Ctrl+Z                           | On      |
| Redo                         | Ctrl+Y                           | On      |
| Redo                         | Ctrl+Shift+Z                     | On      |
| Move to document start/end   | Ctrl+Home / Ctrl+End             | On      |
| Select to document start/end | Ctrl+Shift+Home / Ctrl+Shift+End | On      |

While a text field is focused, this mod consumes an enabled shortcut even when it would not change anything. RimWorld key bindings that use the same key, such as map search assigned to Z, do not run. A shortcut that is turned off is left for the game.
Home/End alone still move to the start or end of the current line as usual. Hold Ctrl (or Command) to jump to the start or end of the whole document.

## History

- Each text field has its own history.
- Each field keeps up to a configurable number of undo and redo steps. The limit can be set from 100 to 1000 in the mod settings (default 100). The oldest step is discarded when a stack exceeds the limit.
- History remains while that field is shown, even if focus moves to another field in the same window.
- When the window closes, or the field is no longer drawn, that field's history is discarded.
- Continuous typing is one step, and consecutive spaces are a separate step. A new line, a paste, or a cut starts a new step. Consecutive deletes stay one step.
- Undo restores the text, the caret, and the selection together.
- Read-only text areas are excluded because they cannot be edited.
- Password fields are currently excluded because their stable editing content is not available for history tracking.

By default, if the game rather than the player changes or overwrites a text field, that field's history is cleared and the new text becomes the starting point. Turn on **Also undo text overwritten by the game** to keep the previous text on the undo stack instead of clearing the history. This option is off by default.

If the game reuses the same text field for another target and the text is exactly the same, the mod cannot detect that the target changed. In that case, history from the previous target may carry over even while this option is off.

## Supported RimWorld versions

- `1.4`, `1.5`, `1.6`, `1.7`

## Requirements

- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)

## Compatibility

Should be compatible with most mods.

## Save compatibility

This mod does not modify save files, so you can add or remove it at any time.

## License

- MIT

## AI Usage Disclosure

This mod was independently planned, designed, and its core functionality implemented by the author.
AI was used to assist with analyzing the game's internal logic and certain repetitive tasks. All code and work results were personally reviewed and verified by the author.
