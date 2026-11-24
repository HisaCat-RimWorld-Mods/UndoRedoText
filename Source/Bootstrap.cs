using HarmonyLib;
using Verse;

namespace HisaCat.UndoRedoText
{
    [StaticConstructorOnStartup]
    internal static class Bootstrap
    {
        public const string id = "cat.hisa.rimworld.mod.UndoRedoText";

        static Bootstrap()
        {
            var harmony = new Harmony(id);

            harmony.PatchAll(typeof(Bootstrap).Assembly);

            Logger.Message("Finished applying patches.");
        }
    }
}
