namespace HisaCat.UndoRedoText
{
    internal static class Logger
    {
        public static void Message(string message)
            => Verse.Log.Message($"[{nameof(UndoRedoText)}] {message}");

        public static void Error(string message)
            => Verse.Log.Error($"[{nameof(UndoRedoText)}] {message}");
    }
}
