using System.Reflection;
using HarmonyLib;
using RimMind.Presentation.Api;
using Verse;
using Verse.AI;

namespace RimMind.Memory.Aggregation
{
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
    public static class Patch_StartJob_Memory
    {
        private static readonly FieldInfo? PawnField = AccessTools.Field(typeof(Pawn_JobTracker), "pawn");

        static void Postfix(Pawn_JobTracker __instance, Job newJob)
        {
            if (!RimMindMemoryMod.CurrentSettings.enableMemory) return;
            if (!RimMindMemoryMod.CurrentSettings.triggerWorkSession) return;
            var pawn = PawnField?.GetValue(__instance) as Pawn;
            if (pawn == null || !RimMindPawnLookup.IsActiveSpawnedColonist(pawn)) return;

            var settings = RimMindMemoryMod.CurrentSettings;
            WorkSessionAggregator.Instance?.OnJobStarted(
                pawn, newJob,
                settings.maxActive, settings.maxArchive,
                settings.idleGapThresholdTicks,
                settings.minAggregationCount);
        }
    }
}
