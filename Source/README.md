# Memory runtime map

RimMind-Memory owns per-game pawn and narrator memory. It has no
request coordinator: external writes enter through Core's memory capability,
and event producers write to the same world-component state owner.

## Reading order

1. `RimMindMemoryMod.cs` — composition, Harmony setup, and Core extension registration.
2. `RimMindMemoryAPI.cs` and `Core/RimMindMemoryBridge.cs` — public compatibility and typed Core boundary.
3. `Data/RimMindMemoryWorldComponent.cs` — per-game state ownership and lifecycle.
4. `Data/MemoryStoreBase.cs`, `PawnMemoryStore.cs`, and `NarratorMemoryStore.cs` — layer, identity, capacity, and ordering rules.
5. `Triggers/MemoryTriggerHelper.cs`, `Aggregation/`, `Decay/`, and `DarkMemory/` — memory producers and policies.
6. `Injection/` and `Data/MemorySnapshotService.cs` — context consumers and remote snapshot boundary.
7. `../Tests/README.md` — compact permanent contracts.

## Main flows

```text
game event or external API
  -> MemoryTriggerHelper or RimMindMemoryBridge
  -> RimMindMemoryWorldComponent
  -> PawnMemoryStore / NarratorMemoryStore
  -> context providers and snapshot synchronization
```

```text
RimWorld settings or Core settings tab
  -> MemorySettingsDrawer
  -> RimMindMemorySettings
```

## Dual temporal decay

- **Daily geometric storage decay** (`Decay/ImportanceDecayManager.cs`, `Core/ImportanceDecayCalculator.cs`): applies to non-pinned entries in both **Active** and **Archive** (`isPinned` and `Dark` entries are exempt): `I_{d+1} = max(0, I_d * (1 - clamp(r, 0, 1)))` (default `r = 0.02`); non-pinned entries below `minThreshold` are pruned.
- **Retrieval-time hyperbolic recency scoring** (`Core/MemoryRetrievalScorer.cs`): pinned entries score `10000 + I`; non-pinned entries score `I * (1 / (1 + 0.33 * daysAgo)) * w_type * w_rel`, where `daysAgo = max(0, currentTick - tick) / 60000`, `w_type` is `Event: 1.3`, `Manual: 1.5`, `Dark: 2.0` (else `1.0`), and `w_rel` is `2.0` on normalized `targetPawnId` match or `1.75` on `targetName` content match (else `1.0`).

## Boundaries

- Child modules write through `RimMindAPI.Memory`; they do not access stores or the world component.
- `RimMindMemoryWorldComponent` owns persistent per-game state.
- `MemoryStoreBase` owns shared three-layer rules; derived stores express target-specific entry behavior.
- Providers read state and format context. They do not own storage transitions.
- `WorkingMemory/` preserves old save types and Scribe labels only. Its provider and debug viewer read existing entries without creating buffers or trimming data; new memories use the three-layer stores. The old capacity setting is no longer exposed.
- `MemoryContextProvider` also publishes synchronous pawn and narrator briefs through Core's public provider registry for optional consumers; Verse reads occur on the main thread.
- Network and serialization work stays behind the snapshot and Core storage boundaries.
- Verse and Unity side effects remain on the main thread.

## Focused verification

```powershell
dotnet test RimMind-Memory/Tests/RimMindMemory.Tests.csproj -c Release
dotnet build RimMind-Memory/Source/RimMindMemory.csproj -c Release
```

Count discovered cases with the root test-budget script (all projects per mod < 1000).
The game Autotester remains separate and is currently blocked by missing resources.
