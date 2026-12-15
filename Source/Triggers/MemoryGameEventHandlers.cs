using System;
using System.Collections.Generic;
using System.Linq;
using RimMind.Application.Common.Helpers;
using RimMind.Application.Features.GameEvents;
using RimMind.Domain.ValueObjects;
using RimMind.Memory.Data;
using RimMind.Presentation.Api;
using RimWorld;
using Verse;

namespace RimMind.Memory.Triggers
{
    /// <summary>
    /// Subscribes RimMind-Memory to Core's canonical <see cref="RimMindAPI.GameEvents"/> bus
    /// for skill level-ups, hediffs, pawn deaths, and storyteller incidents instead of
    /// installing duplicate Harmony patches.
    /// </summary>
    public static class MemoryGameEventHandlers
    {
        public const float MinHediffSeverity = 0.20f;
        public const int InjuryCoalesceWindowTicks = 2500;

        private static readonly KeyedCooldownGate<int> LastInjuryTickByPawn = new KeyedCooldownGate<int>(256);

        private static readonly Dictionary<string, float> CategoryImportances =
            new Dictionary<string, float>(StringComparer.Ordinal)
            {
                ["ThreatBig"] = 0.9f,
                ["DiseaseHuman"] = 0.75f,
                ["ThreatSmall"] = 0.7f,
                ["GiveQuest"] = 0.65f,
                ["OrbitalVisitor"] = 0.6f,
                ["FactionArrival"] = 0.6f,
            };

        private static readonly (string Token, float Importance)[] NameTokenImportances =
        {
            ("Death", 1.0f),
            ("Execution", 1.0f),
            ("Funeral", 0.9f),
            ("Burial", 0.9f),
            ("Raid", 0.9f),
            ("Siege", 0.9f),
            ("MechCluster", 0.9f),
            ("Infestation", 0.85f),
            ("Hive", 0.85f),
            ("Fire", 0.85f),
            ("Explosion", 0.85f),
            ("Tornado", 0.85f),
            ("Meteor", 0.85f),
            ("Wedding", 0.85f),
            ("Joiner", 0.85f),
            ("Wanderer", 0.85f),
            ("Research", 0.8f),
            ("Disease", 0.75f),
            ("Plague", 0.75f),
            ("Flu", 0.75f),
            ("Birthday", 0.7f),
            ("Anniversary", 0.7f),
            ("Quest", 0.65f),
            ("Trader", 0.6f),
            ("Visitor", 0.6f),
            ("Caravan", 0.6f),
        };

        internal static void Register(string ownerModId)
        {
            RimMindAPI.GameEvents.UnsubscribeByOwner(ownerModId);
            RimMindAPI.GameEvents.Subscribe<SkillLevelUpGameEvent>(ownerModId, OnSkillLevelUp);
            RimMindAPI.GameEvents.Subscribe<HediffAddedGameEvent>(ownerModId, OnHediffAdded);
            RimMindAPI.GameEvents.Subscribe<PawnKilledGameEvent>(ownerModId, OnPawnKilled);
            RimMindAPI.GameEvents.Subscribe<IncidentExecutedGameEvent>(ownerModId, OnIncidentExecuted);
        }

        internal static void ClearCooldowns() => LastInjuryTickByPawn.Clear();

        public static bool ShouldRecordHediff(
            bool isBad,
            bool isTendable,
            bool makesSickThought,
            float severity,
            bool isLifeThreatening,
            int nowTick,
            int? lastRecordedTick,
            int coalesceWindowTicks = InjuryCoalesceWindowTicks)
        {
            if (!GameEventSignificancePolicy.IsSignificantInjury(
                    isBad,
                    isTendable,
                    makesSickThought,
                    isLifeThreatening,
                    severity,
                    MinHediffSeverity))
            {
                return false;
            }
            if (!isLifeThreatening
                && lastRecordedTick.HasValue
                && nowTick >= lastRecordedTick.Value
                && (nowTick - lastRecordedTick.Value) < coalesceWindowTicks)
            {
                return false;
            }
            return true;
        }

        public static bool ShouldRecordNarratorDeath(
            bool isColonyMember,
            bool isHumanlike,
            bool isNamed,
            bool hasColonistRelation,
            bool isMajorFactionLeader)
        {
            if (isColonyMember) return true;
            if (isHumanlike && isNamed && hasColonistRelation) return true;
            if (isMajorFactionLeader) return true;
            return false;
        }

        private static void OnSkillLevelUp(SkillLevelUpGameEvent evt)
        {
            if (evt == null || evt.NewLevel <= evt.OldLevel) return;
            if (!MemoryTriggerHelper.ShouldProcess(RimMindMemoryMod.CurrentSettings.triggerSkillLevelUp)) return;

            try
            {
                var pawn = evt.PawnRef as Pawn ?? RimMindPawnLookup.FindPawnByNumber(evt.PawnId);
                if (pawn == null || !RimMindPawnLookup.IsActiveSpawnedColonist(pawn) || pawn.Name == null) return;

                float importance = evt.NewLevel >= 15 ? 0.7f : 0.5f;
                string skillLabel = !string.IsNullOrEmpty(evt.SkillLabel)
                    ? evt.SkillLabel!
                    : (!string.IsNullOrEmpty(evt.SkillDefName)
                        ? evt.SkillDefName
                        : RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.Skill", "Skill"));
                string content = RimMindAPI.Text.TrOr(
                    "RimMind.Memory.Trigger.SkillUp",
                    "{0} skill increased to level {1} ({2}→{3})",
                    skillLabel,
                    evt.NewLevel.ToString(),
                    evt.OldLevel.ToString(),
                    evt.NewLevel.ToString());
                MemoryTriggerHelper.WriteMemory(pawn, content, MemoryType.Event, importance);
            }
            catch (Exception ex)
            {
                RimMindErrors.Warn($"[RimMind-Memory] SkillLevelUp handler error: {ex.Message}");
            }
        }

        private static void OnHediffAdded(HediffAddedGameEvent evt)
        {
            if (evt == null) return;
            if (!MemoryTriggerHelper.ShouldProcess(RimMindMemoryMod.CurrentSettings.triggerInjury)) return;

            if (!ShouldRecordHediff(
                    evt.IsBad,
                    evt.Tendable,
                    evt.MakesSickThought,
                    evt.Severity,
                    evt.IsLifeThreatening,
                    0,
                    null))
            {
                return;
            }

            var pawn = evt.PawnRef as Pawn ?? RimMindPawnLookup.FindPawnByNumber(evt.PawnId);
            if (pawn == null || !RimMindPawnLookup.IsActiveSpawnedColonist(pawn) || pawn.Name == null) return;

            try
            {
                int now = Find.TickManager?.TicksGame ?? 0;
                int cooldownTicks = evt.IsLifeThreatening ? 0 : InjuryCoalesceWindowTicks;
                if (!LastInjuryTickByPawn.TryEnter(pawn.thingIDNumber, now, cooldownTicks))
                    return;

                var hediff = evt.HediffRef as Hediff;
                float importance = EstimateHediffImportance(evt, hediff);
                string label = !string.IsNullOrEmpty(evt.HediffLabelCap)
                    ? evt.HediffLabelCap!
                    : (!string.IsNullOrEmpty(evt.HediffLabel) ? evt.HediffLabel : evt.HediffDefName);
                string part = !string.IsNullOrEmpty(evt.PartLabel)
                    ? evt.PartLabel!
                    : RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.FullBody", "Whole Body");
                string content = RimMindAPI.Text.TrOr(
                    "RimMind.Memory.Trigger.Contracted",
                    "Contracted {0} ({1})",
                    label,
                    part);

                string pawnId = !string.IsNullOrEmpty(pawn.ThingID) ? pawn.ThingID : pawn.thingIDNumber.ToString();
                MemoryTriggerHelper.WriteMemory(
                    pawn,
                    content,
                    MemoryType.Event,
                    importance,
                    upgradeNarrator: true,
                    pawnId: pawnId);
            }
            catch (Exception ex)
            {
                RimMindErrors.Warn($"[RimMind-Memory] HediffAdded handler error: {ex.Message}");
            }
        }

        private static float EstimateHediffImportance(HediffAddedGameEvent evt, Hediff? hediff)
        {
            if (hediff?.def != null)
            {
                if (hediff.def.lethalSeverity > 0f) return 0.9f;
                if (hediff.def.chronic) return 0.8f;
                if (hediff.def.tendable) return 0.7f;
                if (hediff.def.makesSickThought) return 0.6f;
                return 0.5f;
            }

            if (evt.IsLifeThreatening) return 0.9f;
            if (evt.Tendable) return 0.7f;
            if (evt.MakesSickThought) return 0.6f;
            return 0.5f;
        }

        private static void OnPawnKilled(PawnKilledGameEvent evt)
        {
            if (evt == null) return;
            var settings = RimMindMemoryMod.CurrentSettings;
            if (!settings.enableMemory || !settings.triggerDeath) return;

            try
            {
                var wc = RimMindMemoryWorldComponent.Instance;
                if (wc == null) return;

                var dead = evt.DeadPawnRef as Pawn;
                if (dead == null) return;

                int now = Find.TickManager?.TicksGame ?? 0;
                string deadName = !string.IsNullOrEmpty(evt.DeadPawnName)
                    ? evt.DeadPawnName
                    : (dead.Name?.ToStringShort
                        ?? dead.def?.label
                        ?? RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.Unknown", "Unknown"));
                string deadTargetId = !string.IsNullOrEmpty(dead.ThingID)
                    ? dead.ThingID
                    : dead.thingIDNumber.ToString();

                bool hadRelatedColonist = false;
                if (evt.RelatedColonistIds != null)
                {
                    for (int i = 0; i < evt.RelatedColonistIds.Count; i++)
                    {
                        var colonist = RimMindPawnLookup.FindPawnByNumber(evt.RelatedColonistIds[i]);
                        if (colonist == null || colonist == dead) continue;
                        hadRelatedColonist = true;
                        try
                        {
                            string? relation = GetRelationLabel(colonist, dead);
                            string content = relation != null
                                ? RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.RelationDeath", "{0} {1} died", relation, deadName)
                                : RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.Death", "{0} died", deadName);

                            float importance = relation != null ? 1.0f : 0.85f;
                            string colonistPawnId = !string.IsNullOrEmpty(colonist.ThingID)
                                ? colonist.ThingID
                                : colonist.thingIDNumber.ToString();

                            wc.AddPawnMemory(
                                colonist,
                                MemoryEntry.Create(content, MemoryType.Event, now, importance, colonistPawnId, deadTargetId),
                                settings.maxActive,
                                settings.maxArchive);
                        }
                        catch (Exception ex)
                        {
                            RimMindErrors.Warn($"[RimMind-Memory] PawnKilled related colonist memory error: {ex.Message}");
                        }
                    }
                }

                if (!ShouldRecordNarratorDeath(dead, hadRelatedColonist))
                    return;

                string narratorContent = dead.IsFreeNonSlaveColonist
                    ? RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.ColonistDeath", "Colonist {0} died", deadName)
                    : RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.Death", "{0} died", deadName);

                string attackerStr = !string.IsNullOrEmpty(evt.KillerLabel)
                    ? RimMindAPI.Text.TrOr("RimMind.Memory.Trigger.KilledBy", "(killed by {0})", evt.KillerLabel!)
                    : string.Empty;

                wc.AddNarratorMemory(
                    MemoryEntry.Create(narratorContent + attackerStr, MemoryType.Event, now, 1.0f,
                        deadTargetId, evt.KillerPawnId),
                    settings.narratorMaxActive, settings.narratorMaxArchive);
            }
            catch (Exception ex)
            {
                RimMindErrors.Warn($"[RimMind-Memory] PawnKilled handler error: {ex.Message}");
            }
        }

        private static bool ShouldRecordNarratorDeath(Pawn dead, bool hasColonistRelation)
        {
            bool isColonyMember = dead.IsColonist || dead.IsPrisonerOfColony || dead.IsSlaveOfColony;
            bool isHumanlike = dead.RaceProps?.Humanlike == true;
            bool isNamed = dead.Name != null && !dead.Name.Numerical;
            bool isMajorFactionLeader = dead.Faction != null
                && !dead.Faction.IsPlayer
                && !dead.Faction.temporary
                && !dead.Faction.Hidden
                && dead.Faction.leader == dead;

            return ShouldRecordNarratorDeath(isColonyMember, isHumanlike, isNamed, hasColonistRelation, isMajorFactionLeader);
        }

        private static string? GetRelationLabel(Pawn colonist, Pawn? dead)
        {
            if (colonist == null || dead == null) return null;
            var rel = colonist.relations?.DirectRelations?.FirstOrDefault(r => r.otherPawn == dead);
            if (rel?.def == null) return null;
            string raw = rel.def.LabelCap.RawText;
            return raw.NullOrEmpty() ? null : raw;
        }

        private static void OnIncidentExecuted(IncidentExecutedGameEvent evt)
        {
            if (evt == null) return;
            var settings = RimMindMemoryMod.CurrentSettings;
            if (!settings.enableMemory) return;

            try
            {
                var def = evt.IncidentDefRef as IncidentDef;
                float importance = GetIncidentImportance(evt, def);
                if (importance < settings.narratorEventThreshold) return;

                var wc = RimMindMemoryWorldComponent.Instance;
                if (wc == null) return;

                int now = Find.TickManager?.TicksGame ?? 0;
                string mapTag = RimMindAPI.Text.TrOr("RimMind.Memory.Context.Map", "[Map]");
                string label = !string.IsNullOrEmpty(evt.IncidentLabel)
                    ? evt.IncidentLabel!
                    : (def != null && !def.LabelCap.RawText.NullOrEmpty() ? def.LabelCap.RawText : evt.IncidentDefName);
                string narratorText = !string.IsNullOrEmpty(evt.FactionName)
                    ? RimMindAPI.Text.TrOr("RimMind.Memory.Context.FromFaction", "({0} from {1})", label, evt.FactionName!)
                    : label;
                string content = $"{mapTag} {narratorText}";

                wc.AddNarratorMemory(
                    MemoryEntry.Create(content, MemoryType.Event, now, importance),
                    settings.narratorMaxActive, settings.narratorMaxArchive);
            }
            catch (Exception ex)
            {
                RimMindErrors.Warn($"[RimMind-Memory] IncidentExecuted handler error: {ex.Message}");
            }
        }

        private static float GetIncidentImportance(IncidentExecutedGameEvent evt, IncidentDef? def)
        {
            float categoryScore = 0.3f;
            string? catName = evt.CategoryDefName ?? def?.category?.defName;
            if (!string.IsNullOrEmpty(catName) && CategoryImportances.TryGetValue(catName!, out float mapped))
            {
                categoryScore = mapped;
            }
            else if (def?.category == IncidentCategoryDefOf.ThreatBig)
            {
                categoryScore = 0.9f;
            }
            else if (def?.category == IncidentCategoryDefOf.ThreatSmall)
            {
                categoryScore = 0.7f;
            }

            string name = evt.IncidentDefName ?? def?.defName ?? string.Empty;
            for (int i = 0; i < NameTokenImportances.Length; i++)
            {
                if (name.Contains(NameTokenImportances[i].Token) && NameTokenImportances[i].Importance > categoryScore)
                    return NameTokenImportances[i].Importance;
            }
            return categoryScore;
        }
    }
}
