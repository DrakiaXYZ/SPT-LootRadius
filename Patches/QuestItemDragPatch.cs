using DrakiaXYZ.LootRadius.Helpers;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System.Reflection;

namespace DrakiaXYZ.LootRadius.Patches
{
    /// <summary>
    /// Don't allow dragging quest items out of the nearby items, as they could end up outside of the quest inventory.
    /// They can still be picked up with Ctrl+Click
    /// </summary>
    internal class QuestItemDragPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.CanDrag));
        }

        [PatchPrefix]
        public static bool PatchPrefix(GridView __instance, ref bool __result, ItemContext itemContext)
        {
            if (itemContext.Item.QuestItem && LootRadiusPanel.IsLootRadiusGrid(__instance))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }
}
