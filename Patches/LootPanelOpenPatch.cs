using Comfort.Common;
using DrakiaXYZ.LootRadius.Helpers;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;
using Task = Il2CppSystem.Threading.Tasks.Task;

namespace DrakiaXYZ.LootRadius.Patches
{
    /// <summary>
    /// Show the nearby items in the right hand panel, when the inventory is opened without looting anything
    /// </summary>
    public class LootPanelOpenPatch : ModulePatch
    {
        private static int _showCount = 0;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemsPanel), nameof(ItemsPanel.Show));
        }

        [PatchPostfix]
        public static async void PatchPostfix(
            ItemsPanel __instance,
            Task __result,
            ItemContext sourceContext,
            CompoundItem lootItem,
            InventoryController inventoryController,
            ItemsPanel.EItemsTab currentTab,
            bool inRaid,
            SortingTable sortingTable,
            SimpleStashPanel.EStashSearchAvailability searchAvailability)
        {
            // No caller can catch an exception from an async void
            try
            {
                int showCount = ++_showCount;

                // If lootItem isn't null, there's a right hand panel already
                if (!inRaid || lootItem != null)
                {
                    return;
                }

                // The original spreads its work over a few frames
                await __result.AsManaged();

                // The inventory was closed or switched tab in the meantime
                if (showCount != _showCount || __instance == null || __instance._wasClosed)
                {
                    return;
                }

                Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
                if (player == null)
                {
                    return;
                }

                new LootRadiusPanel().Show(__instance, player, sourceContext, inventoryController, sortingTable, searchAvailability, currentTab);
            }
            catch (Exception ex)
            {
                LootRadiusPlugin.LogSource.LogError(ex);
            }
        }
    }
}
