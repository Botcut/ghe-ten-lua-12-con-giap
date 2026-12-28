using System;
using System.Collections.Generic;

namespace TikTokBattleChaos.Core
{
    /// <summary>
    /// Pure deterministic helpers for keeping a player's custom dragged card order
    /// synchronized with authoritative server hand snapshots and Ông Bụt 3-card reordering.
    /// </summary>
    public static class RocketCardOrderHelper
    {
        /// <summary>
        /// Synchronizes <paramref name="savedOrderIds"/> with <paramref name="currentHand"/>:
        /// removes spent/stolen cards, preserves the player's arranged order for existing cards,
        /// and appends newly drawn cards at the end in snapshot order.
        /// </summary>
        public static List<RocketCard> SyncHandOrder(List<int> savedOrderIds, RocketCard[] currentHand)
        {
            var result = new List<RocketCard>();
            if (savedOrderIds == null) return result;

            if (currentHand == null || currentHand.Length == 0)
            {
                savedOrderIds.Clear();
                return result;
            }

            var byId = new Dictionary<int, RocketCard>(currentHand.Length);
            for (int i = 0; i < currentHand.Length; i++)
            {
                RocketCard c = currentHand[i];
                if (c != null && !byId.ContainsKey(c.Id))
                    byId[c.Id] = c;
            }

            var seen = new HashSet<int>();
            var cleanedOrder = new List<int>(currentHand.Length);

            // 1. Keep cards that still exist in hand in the player's custom order
            for (int i = 0; i < savedOrderIds.Count; i++)
            {
                int id = savedOrderIds[i];
                if (byId.TryGetValue(id, out RocketCard card) && seen.Add(id))
                {
                    cleanedOrder.Add(id);
                    result.Add(card);
                }
            }

            // 2. Append any newly drawn / received cards at the end
            for (int i = 0; i < currentHand.Length; i++)
            {
                RocketCard card = currentHand[i];
                if (card != null && seen.Add(card.Id))
                {
                    cleanedOrder.Add(card.Id);
                    result.Add(card);
                }
            }

            savedOrderIds.Clear();
            savedOrderIds.AddRange(cleanedOrder);
            return result;
        }

        /// <summary>
        /// Moves an item inside a mutable list from <paramref name="fromIndex"/> to <paramref name="toIndex"/>.
        /// Returns true if the order actually changed.
        /// </summary>
        public static bool MoveIndex(List<int> ids, int fromIndex, int toIndex)
        {
            if (ids == null || ids.Count < 2) return false;
            if (fromIndex < 0 || fromIndex >= ids.Count) return false;
            int clampedTo = Math.Max(0, Math.Min(ids.Count - 1, toIndex));
            if (fromIndex == clampedTo) return false;

            int moved = ids[fromIndex];
            ids.RemoveAt(fromIndex);
            ids.Insert(clampedTo, moved);
            return true;
        }

        /// <summary>
        /// Returns a new array with the item at <paramref name="fromIndex"/> moved to <paramref name="toIndex"/>.
        /// </summary>
        public static int[] MoveIndexArray(int[] ids, int fromIndex, int toIndex)
        {
            if (ids == null || ids.Length == 0) return Array.Empty<int>();
            var list = new List<int>(ids);
            MoveIndex(list, fromIndex, toIndex);
            return list.ToArray();
        }
    }
}
