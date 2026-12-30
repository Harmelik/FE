using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public static class MapInteractableQuery
    {
        internal static IEnumerable<MapInteractable> Intact(BattleContext context, StageInteractableKindCfg kind) =>
            context.MapEvents.Interactables.Where(p => p.Config.Kind == kind && p.Status == MapInteractableStatus.Intact);

        public static bool NeedsOverflowChoice(BattleUnit unit, MapInteractable point) =>
            CanClaim(unit, point) && unit.Inventory.Count + PhysicalCount(point.Config.RewardKind,
                point.Config.RewardAmount) + PhysicalCount(point.Config.SecondaryRewardKind,
                point.Config.SecondaryRewardAmount) > BattleUnit.MaxInventoryCapacity;

        public static IReadOnlyList<bool> GetSendableSlots(BattleUnit unit, MapInteractable point)
        {
            if (!NeedsOverflowChoice(unit, point)) return Array.Empty<bool>();
            var rewards = new Rewards();
            if (!rewards.Read(point.Config)) return Array.Empty<bool>();
            return Enumerable.Range(0, unit.Inventory.Count).Select(i => rewards.CanSend(unit, i)).ToArray();
        }

        private static int PhysicalCount(StageRewardKindCfg kind, int amount) =>
            kind == StageRewardKindCfg.Weapon || kind == StageRewardKindCfg.Item ? amount : 0;

        private static bool CanClaim(BattleUnit unit, MapInteractable point) =>
            unit != null && unit.Fac == Faction.Player && unit.CanAct && point?.Status == MapInteractableStatus.Intact;

        internal static Action PrepareClaim(BattleContext context, BattleUnit unit, MapInteractable point, int? choice)
        {
            if (!CanClaim(unit, point)) return null;
            var rewards = new Rewards();
            if (!rewards.Read(point.Config) || !rewards.CanCredit(context.MapEvents.Loot) ||
                (rewards.Exp > 0 && !unit.HasBattleProgression)) return null;
            if (NeedsOverflowChoice(unit, point))
            {
                if (!choice.HasValue || (choice != -1 && !rewards.CanSend(unit, choice.Value))) return null;
            }
            else if (choice.HasValue) return null;

            return () =>
            {
                rewards.Apply(context, unit, choice);
                point.Status = MapInteractableStatus.Claimed;
                context.MapEvents.Trigger(StageDialogueTriggerCfg.InteractableClaimed, point.Id, point.Config.DialogueEventId);
            };
        }

        internal static void RecoverStolenChest(BattleContext context, BattleUnit carrier, BattleUnit killer)
        {
            var events = context.MapEvents;
            var point = events.GetInteractable(carrier.StolenChestIds[0]);
            if (point?.Status != MapInteractableStatus.Stolen) return;
            var rewards = new Rewards();
            if (!rewards.Read(point.Config) || !rewards.CanCredit(events.Loot))
                throw new InvalidOperationException($"Cannot credit stolen chest {point.Id}.");

            var recipient = killer?.Fac == Faction.Player && killer.IsOnBoard ? killer : null;
            var expRecipient = recipient ?? context.Units.AllUnits.FirstOrDefault(u => u.IsCommander && u.IsOnBoard);
            rewards.Apply(context, recipient, null, expRecipient);
            point.Status = MapInteractableStatus.Claimed;
            carrier.SetStolenChest(context, null);
            events.RecordEnemyAction(EnemyMapEventKind.ChestRecovered, context.Turns.TurnNumber,
                carrier, point.Id, killer?.Id);
            events.Trigger(StageDialogueTriggerCfg.InteractableClaimed, point.Id, point.Config.DialogueEventId);
        }

        private sealed class Rewards
        {
            private readonly List<InventoryItemEntry> physical = new();
            private readonly List<CardProfile> hand = new();
            private readonly List<int> unlocks = new();
            private long gold;
            public bool CanCredit(BattleLootLedger ledger) => gold + ledger.EarnedGold <= int.MaxValue;
            private int cap;
            public int Exp { get; private set; }

            public bool Read(StageInteractableConfig c) =>
                Add(c.RewardKind, c.RewardId, c.RewardAmount, c.AlsoUnlockCardInCampaign) &&
                Add(c.SecondaryRewardKind, c.SecondaryRewardId, c.SecondaryRewardAmount, c.AlsoUnlockCardInCampaign);

            private bool Add(StageRewardKindCfg kind, int id, int amount, bool unlock)
            {
                if (kind == StageRewardKindCfg.None) return true;
                if (amount <= 0) return false;
                switch (kind)
                {
                    case StageRewardKindCfg.Weapon:
                        if (!Config.Config.Weapon.TryGet(id, out var weapon)) return false;
                        for (int i = 0; i < amount; i++)
                            physical.Add(InventoryItemEntry.FromWeapon(LubanBattleFactory.CreateWeaponProfile(weapon)));
                        break;
                    case StageRewardKindCfg.Item:
                        if (!Config.Config.Item.TryGet(id, out var item)) return false;
                        var profile = LubanBattleFactory.CreateConsumableProfile(item);
                        for (int i = 0; i < amount; i++) physical.Add(InventoryItemEntry.FromConsumable(profile));
                        break;
                    case StageRewardKindCfg.Gold: gold += amount; break;
                    case StageRewardKindCfg.UnitExp: Exp += amount; break;
                    case StageRewardKindCfg.CampaignXpCap: cap += amount; break;
                    case StageRewardKindCfg.CardToHand:
                    case StageRewardKindCfg.CardUnlockPool:
                        if (!Config.Config.Card.TryGet(id, out var card)) return false;
                        if (kind == StageRewardKindCfg.CardToHand)
                        {
                            if (!LubanDeckbuilderService.IsCardRuntimeSupported(card)) return false;
                            var cardProfile = LubanBattleFactory.CreateCardProfile(card);
                            for (int i = 0; i < amount; i++) hand.Add(cardProfile);
                        }
                        if (unlock || kind == StageRewardKindCfg.CardUnlockPool) unlocks.Add(id);
                        break;
                    default: return false;
                }
                return true;
            }

            public bool CanSend(BattleUnit unit, int index)
            {
                if (index < 0 || index >= unit.Inventory.Count) return false;
                int kept = BattleUnit.MaxInventoryCapacity - unit.Inventory.Count + 1;
                return unit.Inventory.Where((_, i) => i != index).Concat(physical.Take(kept))
                    .Any(entry => unit.CanEquipWeapon(entry.Weapon));
            }

            public void Apply(BattleContext context, BattleUnit unit, int? choice, BattleUnit expRecipient = null)
            {
                var ledger = context.MapEvents.Loot;
                if (physical.Count > 0)
                {
                    var inventory = unit == null ? null : new List<InventoryItemEntry>(unit.Inventory);
                    if (choice >= 0)
                    {
                        Store(inventory[choice.Value]);
                        inventory.RemoveAt(choice.Value);
                    }
                    // One choice frees at most one extra slot. Further copies go to convoy.
                    foreach (var entry in physical)
                    {
                        if (inventory != null && inventory.Count < BattleUnit.MaxInventoryCapacity) inventory.Add(entry);
                        else Store(entry);
                    }
                    unit?.ReplaceInventory(inventory);
                }
                ledger.EarnedGold += (int)gold;
                ledger.PendingBonusXpCap += cap;
                foreach (var id in unlocks)
                    if (!ledger.Cards.Contains(id)) ledger.Cards.Add(id);
                foreach (var card in hand) context.Cards.AddRewardToHand(card);
                if (Exp > 0) context.RecordProgressionGain((expRecipient ?? unit)?.ApplyBattleProgressionGain(Exp, 0));

                void Store(InventoryItemEntry entry)
                {
                    if (entry.Kind == BattleItemKind.Weapon) ledger.Weapons.Add(entry.Weapon.ConfigWeaponId);
                    else ledger.Items.Add(new ConsumableBackpackEntry(entry.Consumable.ConfigItemId, entry.RemainingUses));
                }
            }
        }
    }
}
