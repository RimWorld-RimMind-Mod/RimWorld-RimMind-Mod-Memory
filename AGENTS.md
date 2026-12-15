# AGENTS.md — RimMind-Memory

三层认知记忆系统（Active / Archive / Dark），追踪小人活动与殖民地事件，经重要度衰减与近因检索评分注入上下文（跨模组规则见 `../AGENTS.md`）。

## Start here

先读 `Source/README.md`，常用入口：

- 组合根与公共桥：`Source/RimMindMemoryMod.cs`（`ModuleOwnerId = "RimMindMemory"`）、`Source/Core/RimMindMemoryBridge.cs`、`Source/RimMindMemoryAPI.cs`
- 存储与快照：`Source/Data/RimMindMemoryWorldComponent.cs`、`Source/Data/MemoryStoreBase.cs`、`Source/Data/MemorySnapshotService.cs`
- 事件接入：`Source/Triggers/MemoryGameEventHandlers.cs`（订阅 Core `RimMindAPI.GameEvents`）、`Source/Aggregation/WorkSessionAggregator.cs`
- 暗记忆与衰减：`Source/DarkMemory/DarkMemoryUpdater.cs`、`Source/DarkMemory/DarkMemoryResultParserPure.cs`、`Source/Decay/ImportanceDecayManager.cs`、`Source/Core/MemoryRetrievalScorer.cs`
- 上下文注入：`Source/Injection/MemoryContextProvider.cs`、`Source/Injection/WorkingMemoryProvider.cs`

## Structure

```text
Source/
├── Aggregation/  JobMemoryPolicy、WorkSessionAggregator、Patch_StartJob_Memory
├── Core/         ImportanceDecayCalculator、MemoryRetrievalScorer、TimeFormatter、RimMindMemoryBridge
├── DarkMemory/   DarkMemoryUpdater（ScenarioIds.Memory）、DarkMemoryResultParserPure
├── Data/         MemoryEntry、MemoryStoreBase、PawnMemoryStore、NarratorMemoryStore、WorldComponent
├── Decay/        ImportanceDecayManager（Active 与 Archive 同步衰减）
├── Injection/    MemoryContextProvider（memory_pawn L3_State / memory_narrator L4_History）
└── Triggers/     MemoryGameEventHandlers（订阅 Core GameEvents）+ 专属补丁（Relation/MentalBreak）
```

Target: RimWorld 1.6 (`net48`) / 1.7 (`net10.0`)，C# 10.0 / Nullable 继承根 `Directory.Build.props`。

## Local invariants

- 高频通用事件（`SkillLevelUpGameEvent`、`HediffAddedGameEvent`、`PawnKilledGameEvent`、`IncidentExecutedGameEvent`）统一订阅 `RimMindAPI.GameEvents.Subscribe<T>(OwnerModId, ...)`，严禁重复安装这 4 个 Harmony 补丁；仅保留模组专属补丁（`StartJob`、`AddDirectRelation`、`TryStartMentalState`）。
- 继承 `RimMindSubmodBase<RimMindMemorySettings>`，统一使用 `RimMindMemoryMod.CurrentSettings`、`ModuleOwnerId` 与基类 `DoSettingsWindowContents`（Harmony ID `mcocdaa.RimMindMemory`）。
- **双重时间衰减**：① 每日几何衰减（`ImportanceDecayManager.ApplyDecay` 同时作用于 **Active 与 Archive** 非固定条目，`I_{d+1} = I_d * (1 - clamp(r, 0, 1))`，默认 `r = 0.02`，`isPinned` 与 `Dark` 豁免）；② 检索期双曲近因衰减（`MemoryRetrievalScorer`：`score = I * 1/(1 + 0.33*daysAgo) * w_type * w_rel`，固定条目为 `10000 + I`）。
- **上下文层级**：`memory_pawn` 注册在 `ContextLayer.L3_State`（Zone 4 动态状态，priority `0.25`），`memory_narrator` 注册在 `ContextLayer.L4_History`（Zone 3 历史，priority `0.6`），`working_memory` 仅为旧存档只读兼容，不破坏 Zone 1–2 静态前缀缓存。
- 所有公开扩展与服务统一走 v2 `RimMindAPI`（`Context`、`Request`、`Memory`、`Providers`、`RemoteSync`、`Json`、`UI`、`Extensions<T>`、`MainThreadSnapshot`）；公开 `memory.pawn_brief` / `memory.narrator_brief` 必须使用只读 `GetPawnStore(pawn)`。
- 每日清理非活跃 Pawn 状态须走 `RimMindPawnLookup.CollectRetainedColonyPawnIds()`（严禁遍历 `WorldPawns.AllPawnsAlive`）；后台线程禁止读取 Verse 状态或调用 `RimMindAPI.Request.Send`；不得修改 `MemoryType` 枚举值。

## Smallest useful verification

```bash
dotnet test Tests/RimMindMemory.Tests.csproj -c Release -m:2 /p:BuildInParallel=false
dotnet build Source/RimMindMemory.csproj -c Release -m:2 /p:BuildInParallel=false
```
