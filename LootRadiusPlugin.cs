using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using DrakiaXYZ.LootRadius.Helpers;
using DrakiaXYZ.LootRadius.Patches;
using DrakiaXYZ.LootRadius.VersionChecker;
using SPTushonka.Reflection.Patching;

namespace DrakiaXYZ.LootRadius
{
    [BepInPlugin("xyz.drakia.lootradius", "DrakiaXYZ-LootRadius", "1.6.0")]
    [BepInDependency("com.sptushonka.core", "~5.0.0")]
    public class LootRadiusPlugin : BasePlugin
    {
        internal static ManualLogSource LogSource { get; private set; }

        public override void Load()
        {
            LogSource = Log;

            if (!TarkovVersion.CheckEftVersion(Log, MetadataHelper.GetMetadata(this), Config))
            {
                // Don't throw here, BepInEx 6 drops a plugin that throws in Load and the config menu error would never be shown
                return;
            }

            Settings.Init(Config);

            new LootPanelOpenPatch().Enable();
            new QuestItemDragPatch().Enable();
            new DropItemPatch().Enable();
            new DropItemHighlightPatch().Enable();
            new ItemDroppingPatch().Enable();
            new ItemThrownPatch().Enable();
            ModulePatch.Summarise("LootRadius");
        }
    }
}
