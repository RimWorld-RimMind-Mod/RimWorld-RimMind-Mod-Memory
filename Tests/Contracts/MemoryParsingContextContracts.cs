using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using RimMind.Memory.Aggregation;
using RimMind.Memory.Core;
using RimMind.Memory.DarkMemory;
using RimMind.Memory.Data;
using RimMind.Memory.Decay;
using RimMind.Testing;
using Xunit;

namespace RimMind.Memory.Tests.Contracts
{
    [Collection("Memory contracts")]
    public sealed class MemoryParsingContextContracts
    {
        [Fact]
        public void Dark_memory_request_input_and_parsing_preserve_contracts()
        {
            ContractCaseRunner.Run(
                ("pawn and narrator requests carry the merge input", DarkMemoryRequestsCarryMergeInput),
                ("public providers retain the side-effect-free bridge brief contract", PublicProvidersRetainBridgeBriefContract),
                ("invalid JSON returns no replacement value", () =>
                    Assert.Null(DarkMemoryResultParserPure.Parse("not-json", 3))),
                ("missing dark field preserves an empty result", () =>
                {
                    var result = DarkMemoryResultParserPure.Parse("{\"other\":true}", 3);
                    Assert.NotNull(result);
                    Assert.Empty(result!);
                }),
                ("partial entries skip empty values", () =>
                {
                    var result = DarkMemoryResultParserPure.Parse(
                        "{\"dark\":[\"kept\",\"\",null,\"also kept\"]}",
                        3);

                    Assert.Equal(new[] { "kept", "also kept" }, result);
                }),
                ("configured maximum bounds accepted entries", () =>
                {
                    var result = DarkMemoryResultParserPure.Parse(
                        "{\"dark\":[\"one\",\"two\",\"three\"]}",
                        2);

                    Assert.Equal(new[] { "one", "two" }, result);
                }),
                ("unrepairable truncation returns no replacement value", () =>
                    Assert.Null(DarkMemoryResultParserPure.Parse(
                        "{\"dark\":[\"unfinished",
                        3))),
                ("markdown code fences and thinking tags are stripped before parsing", () =>
                {
                    var result = DarkMemoryResultParserPure.Parse(
                        "<think>summarizing day</think>\n```json\n{\"dark\":[\"survived the raid\",\"built shelter\"]}\n```",
                        3);

                    Assert.Equal(new[] { "survived the raid", "built shelter" }, result);
                }),
                ("truncated container after complete string repairs via Core Json", () =>
                {
                    var result = DarkMemoryResultParserPure.Parse(
                        "{\"dark\":[\"first memory\",\"second memory\",",
                        3);

                    Assert.Equal(new[] { "first memory", "second memory" }, result);
                }),
                ("dark memory schema metadata is valid JSON targeting the dark string array", () =>
                {
                    Assert.Equal("DarkMemoryOutput", DarkMemoryResultParserPure.SchemaKey);
                    var schema = JObject.Parse(DarkMemoryResultParserPure.DarkMemoryOutputSchema);
                    Assert.Equal("array", schema["properties"]?["dark"]?["type"]?.Value<string>());
                }));
        }

        [Fact]
        public void Importance_decay_preserves_threshold_and_pinned_boundaries()
        {
            ContractCaseRunner.Run(
                ("zero, full, out-of-range, and NaN rates retain calculator bounds", () =>
                {
                    Assert.Equal(0.8f, ImportanceDecayCalculator.Decay(0.8f, 0f));
                    Assert.Equal(0f, ImportanceDecayCalculator.Decay(0.8f, 1f));
                    Assert.Equal(0f, ImportanceDecayCalculator.Decay(0.8f, 1.5f));
                    Assert.Equal(0.8f, ImportanceDecayCalculator.Decay(0.8f, -0.5f));
                    Assert.Equal(0f, ImportanceDecayCalculator.Decay(float.NaN, 0.2f));
                    Assert.Equal(0.8f, ImportanceDecayCalculator.Decay(0.8f, float.NaN));
                }),
                ("threshold equality is retained while lower values are removed", () =>
                {
                    Assert.False(ImportanceDecayCalculator.ShouldRemove(0.05f, 0.05f));
                    Assert.True(ImportanceDecayCalculator.ShouldRemove(0.049f, 0.05f));
                }),
                ("manager decays active and archive entries and reports removed count", () =>
                {
                    var store = new PawnMemoryStore();
                    store.active.Add(Entry("active", 0.8f));
                    store.active.Add(Entry("active-drop", 0.06f));
                    store.archive.Add(Entry("archive", 0.6f));
                    store.archive.Add(Entry("archive-drop", 0.05f));

                    int removed = ImportanceDecayManager.ApplyDecay(store, 0.25f, 0.05f);

                    Assert.Equal(2, removed);
                    Assert.Equal(0.6f, Assert.Single(store.active).importance, 3);
                    Assert.Equal(0.45f, Assert.Single(store.archive).importance, 3);
                }),
                ("pinned and dark state survives decay", () =>
                {
                    var store = new PawnMemoryStore();
                    store.active.Add(Entry("pinned", 0.01f, pinned: true));
                    store.dark.Add(Entry("dark", 0.01f, pinned: true));

                    int removed = ImportanceDecayManager.ApplyDecay(store, 0.5f, 0.05f);

                    Assert.Equal(0, removed);
                    Assert.Equal(0.01f, Assert.Single(store.active).importance);
                    Assert.Equal(0.01f, Assert.Single(store.dark).importance);
                }));
        }

        [Fact]
        public void Job_memory_policy_classifies_significant_aggregatable_ignored_and_custom_jobs()
        {
            ContractCaseRunner.Run(
                ("significant combat, medical, animal, and social jobs resolve as SignificantSingle", () =>
                {
                    var attack = JobMemoryPolicy.Resolve("AttackMelee");
                    Assert.Equal(JobMemoryKind.SignificantSingle, attack.Kind);
                    Assert.Equal(0.9f, attack.Importance, 3);

                    var rescue = JobMemoryPolicy.Resolve("Rescue");
                    Assert.Equal(JobMemoryKind.SignificantSingle, rescue.Kind);
                    Assert.Equal(0.8f, rescue.Importance, 3);

                    var tend = JobMemoryPolicy.Resolve("TendPatient");
                    Assert.Equal(JobMemoryKind.SignificantSingle, tend.Kind);
                    Assert.Equal(0.8f, tend.Importance, 3);

                    var recruit = JobMemoryPolicy.Resolve("PrisonerAttemptRecruit");
                    Assert.Equal(JobMemoryKind.SignificantSingle, recruit.Kind);
                    Assert.Equal(0.7f, recruit.Importance, 3);
                }),
                ("repetitive work jobs resolve as Aggregatable and idle movement jobs as Ignored", () =>
                {
                    Assert.Equal(JobMemoryKind.Aggregatable, JobMemoryPolicy.Resolve("Sow").Kind);
                    Assert.Equal(JobMemoryKind.Aggregatable, JobMemoryPolicy.Resolve("Mine").Kind);
                    Assert.Equal(JobMemoryKind.Aggregatable, JobMemoryPolicy.Resolve("DoBill").Kind);
                    Assert.Equal(JobMemoryKind.Aggregatable, JobMemoryPolicy.Resolve("HaulToCell").Kind);

                    Assert.Equal(JobMemoryKind.Ignored, JobMemoryPolicy.Resolve("Wait").Kind);
                    Assert.Equal(JobMemoryKind.Ignored, JobMemoryPolicy.Resolve("Goto").Kind);
                    Assert.Equal(JobMemoryKind.Ignored, JobMemoryPolicy.Resolve("Wait_Asleep").Kind);

                    Assert.Equal(JobMemoryKind.Unknown, JobMemoryPolicy.Resolve("UnregisteredJobXYZ").Kind);
                    Assert.Equal(JobMemoryKind.Unknown, JobMemoryPolicy.Resolve(null).Kind);
                }),
                ("custom job rules can be registered dynamically", () =>
                {
                    string customJob = "CustomRitual_" + Guid.NewGuid().ToString("N");
                    JobMemoryPolicy.RegisterRule(customJob, new JobMemoryRule(JobMemoryKind.SignificantSingle, 0.75f));

                    var resolved = JobMemoryPolicy.Resolve(customJob);
                    Assert.Equal(JobMemoryKind.SignificantSingle, resolved.Kind);
                    Assert.Equal(0.75f, resolved.Importance, 3);
                }));
        }

        [Fact]
        public void Trigger_filtering_dark_memory_gate_and_store_pruning_contracts_hold()
        {
            ContractCaseRunner.Run(
                ("dark memory skips LLM call when todayEntries is empty and does not persist pawnJitter", () =>
                {
                    string darkSource = ReadMemorySource("DarkMemory/DarkMemoryUpdater.cs");
                    Assert.Equal(2, CountOccurrences(darkSource, "if (todayEntries.Count == 0) return;"));
                    Assert.DoesNotContain("todayEntries.Count == 0 && darkList.Count == 0", darkSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("Scribe_Collections.Look(ref _pawnJitter", darkSource, StringComparison.Ordinal);
                }),
                ("game events subscribe to Core bus without duplicate Harmony patches and keep death/injury filters", () =>
                {
                    string handlersSource = ReadMemorySource("Triggers/MemoryGameEventHandlers.cs");
                    Assert.DoesNotContain("[HarmonyPatch", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindAPI.GameEvents.Subscribe<SkillLevelUpGameEvent>", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindAPI.GameEvents.Subscribe<HediffAddedGameEvent>", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindAPI.GameEvents.Subscribe<PawnKilledGameEvent>", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindAPI.GameEvents.Subscribe<IncidentExecutedGameEvent>", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("if (!ShouldRecordNarratorDeath(dead, hadRelatedColonist))", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("MemoryEntry.Create(content, MemoryType.Event, now, importance, colonistPawnId, deadTargetId)", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("public const float MinHediffSeverity = 0.20f;", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("public const int InjuryCoalesceWindowTicks = 2500;", handlersSource, StringComparison.Ordinal);
                    Assert.Contains("ShouldRecordHediff(", handlersSource, StringComparison.Ordinal);
                }),
                ("relation trigger writes forward and reverse memories with targetPawnId", () =>
                {
                    string relSource = ReadMemorySource("Triggers/Patch_AddRelation.cs");
                    string helperSource = ReadMemorySource("Triggers/MemoryTriggerHelper.cs");
                    Assert.Contains("WriteRelationMemory(pawn, otherPawn, content, importance, upgradeNarrator: true);", relSource, StringComparison.Ordinal);
                    Assert.Contains("WriteRelationMemory(otherPawn, pawn, reverseContent, importance, upgradeNarrator: false);", relSource, StringComparison.Ordinal);
                    Assert.Contains("MemoryTriggerHelper.WriteMemory(", relSource, StringComparison.Ordinal);
                    Assert.Contains("MemoryEntry.Create(content, type, now, importance, pawnId, targetPawnId)", helperSource, StringComparison.Ordinal);
                }),
                ("world component and work session aggregator prune inactive pawns daily", () =>
                {
                    string worldSource = ReadMemorySource("Data/RimMindMemoryWorldComponent.cs");
                    string workSource = ReadMemorySource("Aggregation/WorkSessionAggregator.cs");
                    Assert.Contains("PrunePawnStores(_pawnStores, retainedIds, MaxRetainedInactivePawnStores);", worldSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindPawnLookup.CollectRetainedColonyPawnIds()", worldSource, StringComparison.Ordinal);
                    Assert.Contains("WorldScopedComponentCache<RimMindMemoryWorldComponent>", worldSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("AllPawnsAlive", worldSource, StringComparison.Ordinal);
                    Assert.Contains("PruneInactiveSessions(", workSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindPawnLookup.GetSpawnedColonistsSafe(map)", workSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("FreeColonistsSpawned", workSource, StringComparison.Ordinal);
                }),
                ("dark memory requests attach coalesce key, 1-day TTL, TickStagger, and clean Core extension metadata", () =>
                {
                    string darkSource = ReadMemorySource("DarkMemory/DarkMemoryUpdater.cs");
                    string cooldownSource = ReadMemorySource("Extensions/MemoryModCooldown.cs");
                    string skipSource = ReadMemorySource("Extensions/MemoryActionSkipCheck.cs");
                    string parserSource = ReadMemorySource("DarkMemory/DarkMemoryResultParserPure.cs");
                    string bioTabSource = ReadMemorySource("UI/BioTabMemoryPatch.cs");
                    string drawerSource = ReadMemorySource("Settings/MemorySettingsDrawer.cs");

                    Assert.Equal(2, CountOccurrences(darkSource, ".WithCoalesceKey(BuildCoalesceKey(npcId))"));
                    Assert.Equal(2, CountOccurrences(darkSource, ".WithMaxQueueWaitTicks(DarkMemoryMaxQueueWaitTicks)"));
                    Assert.Contains(".WithRequireAliveColonist(false)", darkSource, StringComparison.Ordinal);
                    Assert.Contains("TickStagger.IsDue(", darkSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("0x7feb352du", darkSource, StringComparison.Ordinal);

                    Assert.Contains("BaseModCooldownTicks = 3000", cooldownSource, StringComparison.Ordinal);
                    Assert.Contains("Id => DarkMemoryUpdater.RequestModId", cooldownSource, StringComparison.Ordinal);
                    Assert.Contains("OwnerModId => RimMindMemoryMod.ModuleOwnerId", cooldownSource, StringComparison.Ordinal);
                    Assert.Contains("ShouldSkip(in SkipCheckArgs args) => false;", skipSource, StringComparison.Ordinal);

                    Assert.DoesNotContain("using RimMind.Application.Features.Json", parserSource, StringComparison.Ordinal);
                    Assert.Contains("RimMindAPI.Json.TryDeserializeWithRepair", parserSource, StringComparison.Ordinal);

                    Assert.Contains("IBioTabBadgeProvider", bioTabSource, StringComparison.Ordinal);
                    Assert.Contains("GetPawnStore(pawn)", bioTabSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("GetOrCreatePawnStore", bioTabSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("[HarmonyPatch", bioTabSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("AccessTools.Field", bioTabSource, StringComparison.Ordinal);

                    Assert.Contains("SettingsUIDrawer.DrawScrollableSettingsPage", drawerSource, StringComparison.Ordinal);
                    Assert.DoesNotContain("EstimateSettingsHeight", drawerSource, StringComparison.Ordinal);
                }));
        }

        private static void DarkMemoryRequestsCarryMergeInput()
        {
            string source = ReadMemorySource("DarkMemory/DarkMemoryUpdater.cs");
            int pawnStart = source.IndexOf(
                "var npcId = $\"NPC-{pawn.thingIDNumber}\";",
                StringComparison.Ordinal);
            int narratorStart = source.IndexOf(
                "var npcId = \"NPC-storyteller\";",
                StringComparison.Ordinal);

            Assert.True(pawnStart >= 0, "Pawn request block was not found.");
            Assert.True(narratorStart > pawnStart, "Narrator request block was not found.");

            AssertRequestCarriesMergeInput(source, pawnStart, narratorStart, "Pawn");
            AssertRequestCarriesMergeInput(source, narratorStart, source.Length, "Narrator");
        }

        private static void PublicProvidersRetainBridgeBriefContract()
        {
            string worldSource = ReadMemorySource("Data/RimMindMemoryWorldComponent.cs");
            string providerSource = ReadMemorySource("Injection/MemoryContextProvider.cs");

            string pawnStoreQuery = SliceMethod(
                worldSource,
                "internal PawnMemoryStore? GetPawnStore(Pawn pawn)");
            string compactPawnStoreQuery = RemoveWhitespace(pawnStoreQuery);
            Assert.Equal(
                "internalPawnMemoryStore?GetPawnStore(Pawnpawn)" +
                "{lock(_storesLock){return_pawnStores.TryGetValue(pawn.thingIDNumber,outvarstore)?store:null;}}",
                compactPawnStoreQuery);
            Assert.Equal(1, CountOccurrences(pawnStoreQuery, "TryGetValue"));
            Assert.DoesNotContain("GetOrCreate", pawnStoreQuery, StringComparison.Ordinal);
            Assert.DoesNotContain("_pawnStores[", pawnStoreQuery, StringComparison.Ordinal);
            Assert.DoesNotContain("_pawnStores.Add", pawnStoreQuery, StringComparison.Ordinal);

            string registerMethod = SliceMethod(
                providerSource,
                "public static void Register()");
            Assert.Equal(
                2,
                CountOccurrences(registerMethod, "RimMindAPI.Context.ContextKeys.Register"));
            Assert.Equal(1, CountOccurrences(registerMethod, "GetPawnStore(pawn)"));
            Assert.Contains(
                "var store = wc.GetPawnStore(pawn);",
                registerMethod,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "GetOrCreatePawnStore",
                registerMethod,
                StringComparison.Ordinal);
            int secondContextRegistration = registerMethod.LastIndexOf(
                "RimMindAPI.Context.ContextKeys.Register",
                StringComparison.Ordinal);
            int publicProviderRegistration = registerMethod.IndexOf(
                "RegisterPublicProviders();",
                StringComparison.Ordinal);
            Assert.True(
                publicProviderRegistration > secondContextRegistration,
                "Public providers must be registered after both context providers.");

            string providerFields = SliceSource(
                providerSource,
                "public static class MemoryContextProvider",
                "public static void Register()");
            Assert.Contains(
                "private const string PublicProviderOwner = RimMindMemoryMod.ModuleOwnerId;",
                providerFields,
                StringComparison.Ordinal);
            Assert.Contains(
                "private const int PublicProviderPriority = 100;",
                providerFields,
                StringComparison.Ordinal);

            string publicProviders = RemoveWhitespace(SliceMethod(
                providerSource,
                "private static void RegisterPublicProviders()"));
            Assert.Equal(
                "privatestaticvoidRegisterPublicProviders()" +
                "{RimMindAPI.Providers.RegisterPawnProvider(" +
                "\"memory.pawn_brief\",PublicProviderOwner,BuildPawnBrief," +
                "PublicProviderPriority,overrideExisting:true);" +
                "RimMindAPI.Providers.RegisterStaticProvider(" +
                "\"memory.narrator_brief\",PublicProviderOwner,BuildNarratorBrief," +
                "PublicProviderPriority);}",
                publicProviders);

            string pawnBrief = SliceMethod(
                providerSource,
                "private static string BuildPawnBrief(Pawn pawn)");
            string compactPawnBrief = RemoveWhitespace(pawnBrief);
            Assert.Equal(1, CountOccurrences(pawnBrief, "GetPawnStore(pawn)"));
            Assert.Contains(
                "var store = RimMindMemoryWorldComponent.Instance?.GetPawnStore(pawn);",
                pawnBrief,
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "GetOrCreatePawnStore",
                pawnBrief,
                StringComparison.Ordinal);
            Assert.Contains(
                "if(!RimMindMemoryMod.CurrentSettings.enableMemory)returnstring.Empty;",
                compactPawnBrief,
                StringComparison.Ordinal);
            Assert.Contains(
                "if(store==null||store.IsEmpty)returnstring.Empty;",
                compactPawnBrief,
                StringComparison.Ordinal);
            Assert.Contains("sb.AppendLine(TrOrFallback(\"RimMind.Memory.Context.BriefHeader\"", pawnBrief, StringComparison.Ordinal);
            Assert.Equal(2, CountOccurrences(pawnBrief, "Take(5)"));
            Assert.Equal(
                2,
                CountOccurrences(pawnBrief, "sb.AppendLine($\"- {memory.content}\");"));
            Assert.Contains(
                "if(darkList.Count>0){sb.AppendLine(TrOrFallback(\"RimMind.Memory.Context.BriefLongTerm\",\"[Long-term]\"));" +
                "foreach(varmemoryindarkList.Take(5))" +
                "sb.AppendLine($\"-{memory.content}\");}",
                compactPawnBrief,
                StringComparison.Ordinal);
            Assert.DoesNotContain("store.archive", pawnBrief, StringComparison.Ordinal);
            Assert.Equal(1, CountOccurrences(pawnBrief, "return sb.ToString().TrimEnd();"));

            string narratorBrief = SliceMethod(
                providerSource,
                "private static string BuildNarratorBrief()");
            string compactNarratorBrief = RemoveWhitespace(narratorBrief);
            Assert.Contains(
                "if(!RimMindMemoryMod.CurrentSettings.enableMemory)returnstring.Empty;",
                compactNarratorBrief,
                StringComparison.Ordinal);
            Assert.Contains(
                "if(store==null||store.IsEmpty)returnstring.Empty;",
                compactNarratorBrief,
                StringComparison.Ordinal);
            Assert.Contains("sb.AppendLine(TrOrFallback(\"RimMind.Memory.Context.NarratorBriefHeader\"", narratorBrief, StringComparison.Ordinal);
            Assert.Equal(1, CountOccurrences(narratorBrief, "Take(5)"));
            Assert.Equal(
                1,
                CountOccurrences(narratorBrief, "sb.AppendLine($\"- {memory.content}\");"));
            Assert.DoesNotContain("store.archive", narratorBrief, StringComparison.Ordinal);
            Assert.DoesNotContain("store.dark", narratorBrief, StringComparison.Ordinal);
            Assert.Equal(1, CountOccurrences(narratorBrief, "return sb.ToString().TrimEnd();"));
        }

        private static string SliceMethod(string source, string methodSignature)
        {
            int methodStart = source.IndexOf(methodSignature, StringComparison.Ordinal);
            Assert.True(methodStart >= 0, $"Source method was not found: {methodSignature}");

            int bodyStart = source.IndexOf(
                '{',
                methodStart + methodSignature.Length);
            Assert.True(bodyStart >= 0, $"Source method body was not found: {methodSignature}");

            int bodyEnd = FindMatchingBrace(source, bodyStart);
            return source.Substring(methodStart, bodyEnd - methodStart + 1);
        }

        private static int FindMatchingBrace(string source, int openBrace)
        {
            int depth = 0;
            for (int index = openBrace; index < source.Length; index++)
            {
                if (source[index] == '{')
                {
                    depth++;
                }
                else if (source[index] == '}' && --depth == 0)
                {
                    return index;
                }
            }

            throw new InvalidOperationException("Unbalanced source method braces.");
        }

        private static string SliceSource(string source, string startMarker, string endMarker)
        {
            int start = source.IndexOf(startMarker, StringComparison.Ordinal);
            int end = source.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);

            Assert.True(start >= 0, $"Source marker was not found: {startMarker}");
            Assert.True(end > start, $"Source marker was not found after {startMarker}: {endMarker}");
            return source.Substring(start, end - start);
        }

        private static int CountOccurrences(string source, string value)
        {
            int count = 0;
            int index = 0;
            while ((index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }

        private static string RemoveWhitespace(string value)
        {
            return string.Concat(value.Where(c => !char.IsWhiteSpace(c)));
        }

        private static void AssertRequestCarriesMergeInput(
            string source,
            int start,
            int end,
            string requestName)
        {
            int builderStart = source.IndexOf(
                "var envelope = LlmRequestEnvelopeBuilder",
                start,
                StringComparison.Ordinal);
            Assert.True(
                builderStart >= start && builderStart < end,
                $"{requestName} request envelope builder was not found in its request block.");

            int npcIdCall = source.IndexOf(
                ".WithNpcId(npcId)",
                builderStart,
                StringComparison.Ordinal);
            int inputCall = source.IndexOf(
                ".WithGameStateInfo(currentQuery)",
                builderStart,
                StringComparison.Ordinal);
            int buildCall = source.IndexOf(
                ".Build();",
                builderStart,
                StringComparison.Ordinal);

            Assert.True(
                npcIdCall >= builderStart && npcIdCall < end,
                $"{requestName} request does not set npcId in its envelope builder.");
            Assert.True(
                inputCall >= builderStart && inputCall < end,
                $"{requestName} request does not carry currentQuery in its envelope builder.");
            Assert.True(
                buildCall >= builderStart && buildCall < end,
                $"{requestName} request envelope build was not found in its request block.");
            Assert.True(
                builderStart < npcIdCall,
                $"{requestName} request sets npcId before its envelope builder.");
            Assert.True(
                npcIdCall < inputCall,
                $"{requestName} request carries currentQuery before setting npcId.");
            Assert.True(
                inputCall < buildCall,
                $"{requestName} request builds before carrying currentQuery.");
        }

        private static string ReadMemorySource(string relativePath)
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null &&
                   !Directory.Exists(Path.Combine(directory.FullName, "RimMind-Memory", "Source")))
            {
                directory = directory.Parent;
            }

            Assert.NotNull(directory);
            return File.ReadAllText(Path.Combine(
                directory!.FullName,
                "RimMind-Memory",
                "Source",
                relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }

        [Fact]
        public void Time_context_preserves_elapsed_and_game_date_boundaries()
        {
            ContractCaseRunner.Run(
                ("future events clamp to just now", () =>
                    Assert.Equal("Just now", TimeFormatter.FormatTimeAgo(1000, 0))),
                ("elapsed hours round through the short window", () =>
                {
                    Assert.Equal("About 1h ago", TimeFormatter.FormatTimeAgo(0, 2500));
                    Assert.Equal("About 5h ago", TimeFormatter.FormatTimeAgo(0, 12500));
                }),
                ("same-day history remains today", () =>
                    Assert.Equal("Today", TimeFormatter.FormatTimeAgo(0, 59999))),
                ("three days remains relative", () =>
                    Assert.Equal("3 days ago", TimeFormatter.FormatTimeAgo(0, 180000))),
                ("older history uses the event's own game date rather than nowTick", () =>
                {
                    Assert.Equal("Day 1 00:00", TimeFormatter.FormatTimeAgo(0, 240000));
                    Assert.Equal("Day 2 06:00", TimeFormatter.FormatTimeAgo(75000, 360000));
                }),
                ("game date preserves day and hour", () =>
                    Assert.Equal("Day 2 06:00", TimeFormatter.FormatGameDate(75000))));
        }

        private static MemoryEntry Entry(string id, float importance, bool pinned = false)
        {
            return new MemoryEntry
            {
                id = id,
                content = id,
                type = MemoryType.Work,
                tick = 1,
                importance = importance,
                isPinned = pinned
            };
        }
    }
}
