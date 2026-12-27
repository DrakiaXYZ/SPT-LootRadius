using DrakiaXYZ.LootRadius.Helpers;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;
using UnityEngine;

namespace DrakiaXYZ.LootRadius.Patches
{
    /// <summary>
    /// Every way of dropping an item from the inventory ends up here, such as the discard option or dragging it onto the
    /// nearby items. The item is still in the inventory at this point
    /// </summary>
    internal class ItemDroppingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.ThrowItem));
        }

        [PatchPrefix]
        public static void PatchPrefix(Player.PlayerInventoryController __instance, Item item)
        {
            LootRadiusPanel.Current?.OnItemDropping(__instance, item);
        }
    }

    /// <summary>
    /// This is when a dropped item becomes loot, which can be some time after the player dropped it
    /// </summary>
    internal class ItemThrownPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            // The overload with a direction calls this one
            return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.ThrowItem), new[]
            {
                typeof(Item), typeof(IPlayer), typeof(Vector3), typeof(Quaternion), typeof(Vector3), typeof(Vector3),
                typeof(bool), typeof(bool), typeof(float)
            });
        }

        [PatchPostfix]
        public static void PatchPostfix(LootItem __result)
        {
            // Null if the game failed to create the item
            if (LootRadiusPanel.Current == null || __result == null)
            {
                return;
            }

            try
            {
                LootRadiusPanel.Current.OnItemThrown(__result);
            }
            catch (Exception ex)
            {
                LootRadiusPlugin.LogSource.LogError(ex);
            }
        }
    }
}
