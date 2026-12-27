using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DrakiaXYZ.LootRadius.Helpers
{
    /// <summary>
    /// The nearby items grid, for a single opening of the inventory.
    ///
    /// The grid is a ReferenceGrid, the game's own grid for displaying items that live somewhere else. Adding or removing an
    /// item never touches the item's address, so loot still belongs to its LootItem and is picked up the same way as from the
    /// world. It also refuses to be the target of a move, so items can't end up inside it.
    /// </summary>
    internal class LootRadiusPanel
    {
        private const string GridId = "lootRadiusGrid";
        private const string OwnerId = "67e0b18aeef9ae200b0495f0";

        // Radius around the player's feet where line of sight is ignored, for items that are slightly under the floor
        private const float FloorRadius = 0.35f;

        // How far the center of an item can be inside of a table, wall or floor, and still count as visible
        private const float MaxClippingDepth = 0.05f;

        private readonly ReferenceGrid _grid;
        private readonly Stash _stash;

        // Owners of the items in the grid, by item ID
        private readonly Dictionary<string, ItemController> _lootOwners = new Dictionary<string, ItemController>();

        // The same delegate instance is needed to unsubscribe
        private readonly Action<RemoveItemEventArgs> _onItemRemoved;

        // Items the player is dropping, that aren't in the world yet
        private readonly HashSet<string> _pendingDrops = new HashSet<string>();

        private SimpleStashPanel _stashPanel;
        private InventoryController _inventoryController;

        /// <summary>
        /// The panel that's currently shown, null if there is none
        /// </summary>
        public static LootRadiusPanel Current { get; private set; }

        public LootRadiusPanel()
        {
            _onItemRemoved = OnItemRemoved;

            _stash = Singleton<ItemFactory>.Instance.CreateFakeStash();
            _grid = new ReferenceGrid(GridId, 10, 10, true, false, Array.Empty<ItemFilter>(), _stash);
            _stash.Grids[0] = _grid;

            // The constructor makes itself the owner of the stash, which the UI requires
            new ItemController(_stash, OwnerId, "Nearby Items", false);
        }

        public static bool IsLootRadiusGrid(GridView gridView)
        {
            return gridView != null && gridView.Grid?.ID == GridId;
        }

        public void Show(
            ItemsPanel itemsPanel,
            Player player,
            ItemContext sourceContext,
            InventoryController inventoryController,
            SortingTable sortingTable,
            SimpleStashPanel.EStashSearchAvailability searchAvailability,
            ItemsPanel.EItemsTab currentTab)
        {
            _stashPanel = itemsPanel._simpleStashPanel;
            _inventoryController = inventoryController;

            // Runs when the inventory closes or switches tab. Added first, so we also clean up if something below fails
            itemsPanel.UI.AddDisposable((Il2CppSystem.Action)new Action(Close));
            Current = this;

            AddNearbyItems(player);

            _stashPanel.Show(_stash, inventoryController, sourceContext.CreateChild(_stash), sortingTable, searchAvailability, inventoryController, currentTab);

            // This is null when nothing is being looted, which the game treats as an error when unloading a weapon that isn't
            // in the player's equipment. With an empty list, quick moves and unloads go to the player's equipment
            ItemUiContext.Instance._rightPanelItem = Array.Empty<CompoundItem>();
        }

        /// <summary>
        /// Called when any player starts dropping an item. If it's ours, show it in the grid once it's in the world
        /// </summary>
        public void OnItemDropping(InventoryController inventoryController, Item item)
        {
            if (item != null && inventoryController.ID == _inventoryController.ID)
            {
                _pendingDrops.Add(item.Id);
            }
        }

        /// <summary>
        /// Called for everything that's thrown into the world, including shell casings and items from other players
        /// </summary>
        public void OnItemThrown(LootItem lootItem)
        {
            Item item = lootItem.Item;
            if (item == null || lootItem.ItemOwner == null || !_pendingDrops.Remove(item.Id) || _lootOwners.ContainsKey(item.Id))
            {
                return;
            }

            int gridHeight = _grid.GridHeight;
            if (!AddItem(item, lootItem.ItemOwner))
            {
                return;
            }

            // The grid is already on screen, so its view has to be updated as well
            AddItemView(item, _grid.GetItemLocation(item));
            if (_grid.GridHeight != gridHeight)
            {
                _grid.RaiseResizeEvent();
            }
        }

        private void Close()
        {
            if (Current == this)
            {
                Current = null;
            }
            _pendingDrops.Clear();

            foreach (ItemController owner in _lootOwners.Values)
            {
                owner.RemoveItemEvent -= _onItemRemoved;
            }
            _lootOwners.Clear();

            // The panel is already gone if the raid ended with the inventory open
            if (_stashPanel != null)
            {
                _stashPanel.Close();
            }
        }

        private void AddNearbyItems(Player player)
        {
            Vector3 position = player.Position;
            AddItemsInSphere(player, position, FloorRadius, false);
            AddItemsInSphere(player, position + (Vector3.up * 0.5f), Settings.LootRadius.Value, true);
        }

        private void AddItemsInSphere(Player player, Vector3 position, float radius, bool requireLineOfSight)
        {
            // Loose loot has a trigger collider on the Interactive layer
            int interactiveMask = 1 << LayerMask.NameToLayer("Interactive");
            foreach (Collider collider in Physics.OverlapSphere(position, radius, interactiveMask, QueryTriggerInteraction.Collide))
            {
                LootItem lootItem = collider.GetComponentInParent<LootItem>();

                // Bodies are also a LootItem, but have their own inventory to open
                if (lootItem == null || lootItem is Corpse || lootItem.Item == null || lootItem.ItemOwner == null)
                {
                    continue;
                }

                if (_lootOwners.ContainsKey(lootItem.Item.Id))
                {
                    continue;
                }

                if (requireLineOfSight && !IsLineOfSight(player, lootItem, collider))
                {
                    continue;
                }

                AddItem(lootItem.Item, lootItem.ItemOwner);
            }
        }

        private bool AddItem(Item item, ItemController owner)
        {
            LocationInGrid location = _grid.FindFreeSpace(item);
            if (location == null)
            {
                LootRadiusPlugin.LogSource.LogWarning($"No space in the grid for {item.Id}");
                return false;
            }

            _grid.PlaceItem(item, location);
            _lootOwners.Add(item.Id, owner);
            owner.RemoveItemEvent += _onItemRemoved;
            return true;
        }

        /// <summary>
        /// Called when an item leaves the world, whether we picked it up or someone else did. The grid view only listens to the
        /// owner of the stash, so it has to be told about it
        /// </summary>
        private void OnItemRemoved(RemoveItemEventArgs args)
        {
            try
            {
                // Also called for items inside of the loot, such as a magazine or the contents of a bag. Those aren't in our grid
                Item item = args.Item;
                if (args.Status != CommandStatus.Succeed || !_lootOwners.TryGetValue(item.Id, out ItemController owner))
                {
                    return;
                }

                owner.RemoveItemEvent -= _onItemRemoved;
                _lootOwners.Remove(item.Id);

                LocationInGrid location = _grid.GetItemLocation(item);
                RemoveItemView(item, _grid.CreateItemAddress(location), owner);
                _grid.RemoveItem(item, location);
            }
            catch (Exception ex)
            {
                LootRadiusPlugin.LogSource.LogError(ex);
            }
        }

        private void AddItemView(Item item, LocationInGrid location)
        {
            var gridViews = _stashPanel._simplePanel?._containedGridsView?.GridViews;
            if (gridViews == null)
            {
                return;
            }

            // The same steps the view takes for the items it's opened with
            foreach (GridView gridView in gridViews)
            {
                if (gridView._filterPanel != null)
                {
                    gridView._filterPanel.RegisterItem(item);
                }
                gridView.CreateItemView(item, location, ItemUiContext.Instance);
            }
        }

        private void RemoveItemView(Item item, GridItemAddress address, ItemController owner)
        {
            var gridViews = _stashPanel._simplePanel?._containedGridsView?.GridViews;
            if (gridViews == null)
            {
                return;
            }

            foreach (GridView gridView in gridViews)
            {
                // The view is only removed on success if it was marked as being removed first
                IRemoveHandler removeHandler = gridView;
                removeHandler.OnItemRemoved(new RemoveItemEventArgs(item, address, CommandStatus.Begin, owner));
                removeHandler.OnItemRemoved(new RemoveItemEventArgs(item, address, CommandStatus.Succeed, owner));
            }
        }

        /// <summary>
        /// Return true if the player could see the item from any of their body parts, so we're more likely to find items on
        /// shelves and such
        /// </summary>
        private static bool IsLineOfSight(Player player, LootItem lootItem, Collider collider)
        {
            // The item's own position is no use here, for a lot of items that's on the side that touches the table or wall
            Bounds bounds = collider.bounds;
            Vector3 center = bounds.center;
            Vector3 top = center + (Vector3.up * bounds.extents.y);

            // The game doesn't allow looting through glass either
            int glassMask = LayersMaskController.TransparentLayerMask;
            int obstructionMask = LayersMaskController.HighPolyWithTerrainMask | glassMask;

            string obstruction = null;
            float obstructionDepth = float.MaxValue;
            foreach (var entry in player.MainParts)
            {
                Vector3 start = entry.Value.Position;
                if (!Physics.Linecast(start, center, out RaycastHit hit, obstructionMask) ||
                    !Physics.Linecast(start, top, obstructionMask) ||
                    !Physics.Linecast(start, collider.ClosestPoint(start), obstructionMask))
                {
                    return true;
                }

                // How far the center is behind the surface that's in the way. Measured straight into the surface, so the angle
                // we look at it from doesn't matter. Only the center is used, as the edge of an item can be right behind a thin wall
                float depth = Vector3.Dot(hit.normal, hit.point - center);
                Collider hitCollider = hit.collider;
                bool isGlass = ((1 << hitCollider.gameObject.layer) & glassMask) != 0;
                if (!isGlass && depth <= MaxClippingDepth)
                {
                    return true;
                }

                if (Settings.LogHiddenItems.Value && depth < obstructionDepth)
                {
                    obstruction = $"{hitCollider.name}{(isGlass ? " (glass)" : "")}";
                    obstructionDepth = depth;
                }
            }

            if (Settings.LogHiddenItems.Value)
            {
                LootRadiusPlugin.LogSource.LogInfo($"Not in line of sight: {lootItem.Item.ShortName.Localized()} ({lootItem.Item.TemplateId}) at {center}, {obstructionDepth:0.000}m behind {obstruction}");
            }

            return false;
        }
    }
}
