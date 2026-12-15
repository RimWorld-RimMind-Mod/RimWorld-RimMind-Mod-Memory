using RimMind.Application.Common.Interfaces.Extension;

namespace RimMind.Memory
{
    internal sealed class MemoryToggleBehavior : IToggleBehavior
    {
        public string Id => "memory.toggle";
        public string OwnerModId => RimMindMemoryMod.ModuleOwnerId;
        public bool IsActive => RimMindMemoryMod.CurrentSettings.enableMemory;
        public void Toggle()
        {
            RimMindMemoryMod.CurrentSettings.enableMemory = !RimMindMemoryMod.CurrentSettings.enableMemory;
            RimMindMemoryMod.CurrentSettings.Write();
        }
    }
}
