using Comfort.Common;
using DrakiaXYZ.LootRadius.Helpers;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DrakiaXYZ.LootRadius.Patches
{
    /// <summary>
    /// Drop an item on the ground when it's dragged from the player's inventory to an empty spot in the nearby items
    /// </summary>
    internal class DropItemPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemView), nameof(ItemView.ProcessItem));
        }

        [PatchPrefix]
        public static bool PatchPrefix(DragItemContext dragItemContext, PointerEventData eventData)
        {
            GameObject target = eventData.pointerEnter;

            // Dragging onto another item is for the game to handle, that could be a bag or a stack
            if (target == null || target.GetComponentInParent<ItemView>() != null)
            {
                return true;
            }

            if (!CanDrop(target.GetComponentInParent<GridView>(), dragItemContext))
            {
                return true;
            }

            dragItemContext.DragCancelled();
            Singleton<GameWorld>.Instance.MainPlayer.InventoryController.TryThrowItem(dragItemContext.Item);
            return false;
        }

        public static bool CanDrop(GridView gridView, DragItemContext itemContext)
        {
            if (!LootRadiusPanel.IsLootRadiusGrid(gridView) || gridView.SourceContext?.ViewType != EItemViewType.Inventory)
            {
                return false;
            }

            Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
            Item item = itemContext.Item;
            if (player == null || item == null || item.QuestItem || item.CurrentAddress == null)
            {
                return false;
            }

            InventoryController inventoryController = player.InventoryController;
            return item.Owner?.ID == inventoryController.ID && inventoryController.CanThrow(item);
        }
    }

    /// <summary>
    /// The nearby items grid never accepts items itself, so the game would highlight it as an invalid target
    /// </summary>
    internal class DropItemHighlightPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.HighlightItemViewPosition));
        }

        [PatchPostfix]
        public static void PatchPostfix(GridView __instance, DragItemContext itemContext, ItemContext targetItemContext, bool preview)
        {
            if (!preview && targetItemContext == null && DropItemPatch.CanDrop(__instance, itemContext))
            {
                __instance._highlightPanel.color = GridView.ValidMoveColor;
            }
        }
    }
}
