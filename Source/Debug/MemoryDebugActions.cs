using System.Text;
using LudeonTK;
using RimMind.Domain.ValueObjects;
using RimMind.Presentation.Api;
using RimMind.Memory.Data;
using RimMind.Memory.DarkMemory;
using RimMind.Memory.Decay;
using RimMind.Memory.Injection;
using Verse;

namespace RimMind.Memory.Debug
{
    [StaticConstructorOnStartup]
    public static class MemoryDebugActions
    {
        private static string PawnName(Pawn pawn) => pawn.Name?.ToStringShort ?? pawn.LabelShort;

        [DebugAction("RimMind Memory", "Force Add Memory (selected)", actionType = DebugActionType.Action)]
        public static void ForceAddMemory()
        {
            var pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (pawn == null) { RimMindErrors.Warn("[RimMind-Memory] Select a pawn first."); return; }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var settings = RimMindMemoryMod.CurrentSettings;
            int now = Find.TickManager.TicksGame;
            wc.AddPawnMemory(pawn,
                MemoryEntry.Create("[Debug] Test memory entry", MemoryType.Manual, now, 0.6f),
                settings.maxActive, settings.maxArchive);

            Log.Message($"[RimMind-Memory] Added test memory for {PawnName(pawn)}.");
        }

        [DebugAction("RimMind Memory", "Show Memory State (selected)", actionType = DebugActionType.Action)]
        public static void ShowMemoryState()
        {
            var pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (pawn == null) { RimMindErrors.Warn("[RimMind-Memory] Select a pawn first."); return; }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var store = wc.GetPawnStore(pawn);
            var sb = new StringBuilder();
            sb.AppendLine($"=== {PawnName(pawn)} Memory State ===");
            sb.AppendLine($"[Diag] Memory system enabled: {RimMindMemoryMod.CurrentSettings.enableMemory}");
            sb.AppendLine($"[Diag] API configured: {RimMindAPI.Settings.IsConfigured()}");

            if (store == null)
            {
                sb.AppendLine("\n(No memory store initialized yet for this pawn)");
                Log.Message(sb.ToString());
                return;
            }

            var (activeList, archiveList, darkList) = store.GetSnapshots();
            sb.AppendLine($"\n[Active Memories] {activeList.Count} entries");
            foreach (var e in activeList)
                sb.AppendLine($"  {e.content} (imp={e.importance:F2}, pin={e.isPinned})");

            sb.AppendLine($"\n[Archived Memories] {archiveList.Count} entries");
            foreach (var e in archiveList)
                sb.AppendLine($"  {e.content} (imp={e.importance:F2})");

            sb.AppendLine($"\n[Dark Memories] {darkList.Count} entries");
            foreach (var d in darkList)
                sb.AppendLine($"  {d.content}");

            Log.Message(sb.ToString());
        }

        [DebugAction("RimMind Memory", "Clear Pawn Memory (selected)", actionType = DebugActionType.Action)]
        public static void ClearPawnMemory()
        {
            var pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (pawn == null) { RimMindErrors.Warn("[RimMind-Memory] Select a pawn first."); return; }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) return;

            wc.ClearPawnStore(pawn);
            Log.Message($"[RimMind-Memory] Cleared all memories for {PawnName(pawn)}.");
        }

        [DebugAction("RimMind Memory", "Force Add Narrator Memory", actionType = DebugActionType.Action)]
        public static void ForceAddNarratorMemory()
        {
            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var settings = RimMindMemoryMod.CurrentSettings;
            int now = Find.TickManager.TicksGame;
            wc.AddNarratorMemory(
                MemoryEntry.Create("[Debug] Test narrator entry", MemoryType.Event, now, 0.7f),
                settings.narratorMaxActive, settings.narratorMaxArchive);

            var (activeList, _, _) = wc.NarratorStore.GetSnapshots();
            Log.Message($"[RimMind-Memory] Added test narrator memory. Active count: {activeList.Count}");
        }

        [DebugAction("RimMind Memory", "Show Narrator Memory", actionType = DebugActionType.Action)]
        public static void ShowNarratorMemory()
        {
            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var (activeList, archiveList, darkList) = wc.NarratorStore.GetSnapshots();
            var sb = new StringBuilder("=== Narrator Memory ===\n");

            sb.AppendLine($"[Active Narratives] {activeList.Count} entries");
            foreach (var e in activeList)
                sb.AppendLine($"  {e.content} (imp={e.importance:F2})");

            sb.AppendLine($"\n[Archived Narratives] {archiveList.Count} entries");
            foreach (var e in archiveList)
                sb.AppendLine($"  {e.content} (imp={e.importance:F2})");

            sb.AppendLine($"\n[Dark Narratives] {darkList.Count} entries");
            foreach (var d in darkList)
                sb.AppendLine($"  {d.content}");

            Log.Message(sb.ToString());
        }

        [DebugAction("RimMind Memory", "Force Pawn Dark Memory (selected)", actionType = DebugActionType.Action)]
        public static void ForcePawnDarkMemory()
        {
            var pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (pawn == null) { RimMindErrors.Warn("[RimMind-Memory] Select a pawn first."); return; }

            if (!RimMindAPI.Settings.IsConfigured())
            {
                RimMindErrors.Warn("[RimMind-Memory] API not configured, cannot trigger dark memory.");
                return;
            }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) return;

            var settings = RimMindMemoryMod.CurrentSettings;
            DarkMemoryUpdater.Instance?.TriggerPawnDarkMemoryUpdate(pawn, wc, settings);
            Log.Message($"[RimMind-Memory] Triggered dark memory update for {PawnName(pawn)}.");
        }

        [DebugAction("RimMind Memory", "Force Narrator Dark Memory", actionType = DebugActionType.Action)]
        public static void ForceNarratorDarkMemory()
        {
            if (!RimMindAPI.Settings.IsConfigured())
            {
                RimMindErrors.Warn("[RimMind-Memory] API not configured, cannot trigger dark narrative.");
                return;
            }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var settings = RimMindMemoryMod.CurrentSettings;
            DarkMemoryUpdater.Instance?.TriggerNarratorDarkMemoryUpdate(wc, settings);
            Log.Message("[RimMind-Memory] Triggered narrator dark narrative update.");
        }

        [DebugAction("RimMind Memory", "Trigger Importance Decay", actionType = DebugActionType.Action)]
        public static void TriggerImportanceDecay()
        {
            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var settings = RimMindMemoryMod.CurrentSettings;
            int decayed = 0;
            int removed = 0;

            foreach (var store in wc.AllPawnStores)
            {
                removed += ImportanceDecayManager.ApplyDecay(store, settings.decayRate, settings.minImportanceThreshold);
                var (activeList, archiveList, _) = store.GetSnapshots();
                decayed += activeList.Count + archiveList.Count;
            }

            removed += ImportanceDecayManager.ApplyDecay(wc.NarratorStore, settings.decayRate, settings.minImportanceThreshold);
            if (removed > 0)
                MemoryChangedEvent.Publish(0);

            Log.Message($"[RimMind-Memory] Decay complete: {decayed} memories decayed, {removed} below threshold removed.");
        }

        [DebugAction("RimMind Memory", "Show Working Memory (selected)", actionType = DebugActionType.Action)]
        public static void ShowWorkingMemory()
        {
            var pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (pawn == null) { RimMindErrors.Warn("[RimMind-Memory] Select a pawn first."); return; }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var wm = wc.GetWorkingMemory(pawn);
            if (wm == null || wm.IsEmpty)
            {
                Log.Message("[RimMind-Memory] No legacy working memory for the selected pawn.");
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"=== {PawnName(pawn)} Working Memory ({wm.Entries.Count}/{wm.Capacity}) ===");
            foreach (var e in wm.Entries)
                sb.AppendLine($"  {e.Content} | src={e.Source} | rel={e.Relevance:F2}");

            Log.Message(sb.ToString());
        }

        [DebugAction("RimMind Memory", "Clear Working Memory (selected)", actionType = DebugActionType.Action)]
        public static void ClearWorkingMemory()
        {
            var pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (pawn == null) { RimMindErrors.Warn("[RimMind-Memory] Select a pawn first."); return; }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            wc.ClearWorkingMemory(pawn);
            Log.Message($"[RimMind-Memory] Cleared working memory for {PawnName(pawn)}.");
        }

        [DebugAction("RimMind Memory", "Show Memory Settings Summary", actionType = DebugActionType.Action)]
        public static void ShowMemorySettingsSummary()
        {
            var s = RimMindMemoryMod.CurrentSettings;
            var sb = new StringBuilder("=== RimMind Memory Settings ===");
            sb.AppendLine($"\nenableMemory: {s.enableMemory}");
            sb.AppendLine($"maxActive: {s.maxActive}  maxArchive: {s.maxArchive}  darkCount: {s.darkCount}");
            sb.AppendLine($"narratorMaxActive: {s.narratorMaxActive}  narratorMaxArchive: {s.narratorMaxArchive}  narratorDarkCount: {s.narratorDarkCount}");
            sb.AppendLine($"enableDecay: {s.enableDecay}  decayRate: {s.decayRate}  minImportanceThreshold: {s.minImportanceThreshold}");
            sb.AppendLine($"activeInjectRatio: {s.activeInjectRatio}  archiveInjectRatio: {s.archiveInjectRatio}");
            sb.AppendLine($"narratorActiveInjectRatio: {s.narratorActiveInjectRatio}  narratorArchiveInjectRatio: {s.narratorArchiveInjectRatio}");
            sb.AppendLine($"pawnToNarratorThreshold: {s.pawnToNarratorThreshold}  narratorEventThreshold: {s.narratorEventThreshold}");
            Log.Message(sb.ToString());
        }

        [DebugAction("RimMind Memory", "Show All Pawn Memory Counts", actionType = DebugActionType.Action)]
        public static void ShowAllPawnMemoryCounts()
        {
            var map = Find.CurrentMap;
            if (map == null) { RimMindErrors.Warn("[RimMind-Memory] No current map."); return; }

            var wc = RimMindMemoryWorldComponent.Instance;
            if (wc == null) { RimMindErrors.Warn("[RimMind-Memory] WorldComponent not initialized."); return; }

            var sb = new StringBuilder("=== All Pawn Memory Counts ===");
            foreach (var pawn in RimMindPawnLookup.GetFreeColonistsSafe(map))
            {
                var store = wc.GetPawnStore(pawn);
                if (store == null)
                {
                    sb.AppendLine($"  {PawnName(pawn)}: active=0 archive=0 dark=0");
                    continue;
                }
                var (activeList, archiveList, darkList) = store.GetSnapshots();
                sb.AppendLine($"  {PawnName(pawn)}: active={activeList.Count} archive={archiveList.Count} dark={darkList.Count}");
            }
            Log.Message(sb.ToString());
        }
    }
}
