using RimMind.Application.Common.Interfaces.Extension;
using RimMind.Presentation;
using RimMind.Presentation.Api;
using RimMind.Presentation.Settings;
using RimMind.Memory.Core;
using RimMind.Memory.DarkMemory;
using RimMind.Memory.Injection;
using RimMind.Memory.Triggers;
using RimMind.Memory.UI;
using Verse;

namespace RimMind.Memory
{
    public class RimMindMemoryMod : RimMindSubmodBase<RimMindMemorySettings>
    {
        public const string ModuleOwnerId = "RimMindMemory";

        public RimMindMemoryMod(ModContentPack content) : base(content)
        {
            InitializeHarmony();
            MemoryGameEventHandlers.Register(OwnerModId);

            RimMindAPI.Context.RegisterSchema(
                DarkMemoryResultParserPure.SchemaKey,
                DarkMemoryResultParserPure.DarkMemoryOutputSchema);
            MemoryContextProvider.Register();
            WorkingMemoryProvider.Register();
            RimMindAPI.Memory.RegisterBridge(new RimMindMemoryBridge());
            RimMindAPI.UI.RegisterBioTabBadge(new MemoryBioTabBadgeProvider());
            RimMindAPI.Extensions<ISettingsTab>().Register(new MemorySettingsTab());
            RimMindAPI.Extensions<IToggleBehavior>().Register(new MemoryToggleBehavior());
            RimMindAPI.Extensions<IModCooldown>().Register(new MemoryModCooldown());
            RimMindAPI.Extensions<ISkipCheck>().Register(new MemoryActionSkipCheck());
            Log.Message("[RimMind-Memory] Initialized.");
        }
    }
}
