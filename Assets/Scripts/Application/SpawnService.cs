using System;
using System.Collections.Generic;
using UnityEngine;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Application
{
    public class SpawnService
    {
        private static readonly UnitClass[] ClassDistribution = new[]
        {
            UnitClass.Warrior,
            UnitClass.Archer,
            UnitClass.Warrior,
            UnitClass.Mage,
            UnitClass.Assassin,
            UnitClass.Warrior,
            UnitClass.Archer,
            UnitClass.Mage,
            UnitClass.Warrior,
            UnitClass.Assassin
        };

        public static List<UnitState> GenerateTeamUnits(TeamId team, int count, Rect mapBounds, IReadOnlyList<Rect> obstacles)
        {
            var units = new List<UnitState>();

            // Spawn zones
            // Red on left: x from -13 to -9
            // Blue on right: x from 9 to 13
            float startX = team == TeamId.Red ? -12.5f : 10.5f;
            float stepX = team == TeamId.Red ? 1.0f : -1.0f;

            int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
            int rows = Mathf.CeilToInt((float)count / columns);
            float spacingY = Mathf.Min(1.6f, 12f / Mathf.Max(1, rows));

            float startY = -((rows - 1) * spacingY) / 2f;

            int unitIndex = 0;
            for (int r = 0; r < rows && unitIndex < count; r++)
            {
                for (int c = 0; c < columns && unitIndex < count; c++)
                {
                    int id = (team == TeamId.Red ? 100 : 200) + unitIndex + 1;
                    UnitClass unitClass = ClassDistribution[unitIndex % ClassDistribution.Length];

                    Vector2 pos = new Vector2(startX + c * stepX, startY + r * spacingY);

                    // Validate bounds and obstacles
                    pos.x = Mathf.Clamp(pos.x, mapBounds.xMin + 1.0f, mapBounds.xMax - 1.0f);
                    pos.y = Mathf.Clamp(pos.y, mapBounds.yMin + 1.0f, mapBounds.yMax - 1.0f);

                    // Ensure not in obstacle
                    if (obstacles != null)
                    {
                        for (int o = 0; o < obstacles.Count; o++)
                        {
                            if (obstacles[o].Contains(pos))
                            {
                                pos.y += obstacles[o].height;
                            }
                        }
                    }

                    string prefix = team == TeamId.Red ? "Red" : "Blue";
                    string classShort = unitClass.ToString().Substring(0, 3);
                    string displayName = $"{prefix}_{classShort}_{unitIndex + 1:D2}";

                    var unit = new UnitState(id, displayName, team, unitClass, pos);
                    units.Add(unit);
                    unitIndex++;
                }
            }

            return units;
        }

        public static void SpawnBothTeams(SimulationWorld world, int countPerTeam)
        {
            if (world == null) return;

            var redUnits = GenerateTeamUnits(TeamId.Red, countPerTeam, world.MapBounds, world.Obstacles);
            for (int i = 0; i < redUnits.Count; i++)
            {
                world.AddUnit(redUnits[i]);
            }

            var blueUnits = GenerateTeamUnits(TeamId.Blue, countPerTeam, world.MapBounds, world.Obstacles);
            for (int i = 0; i < blueUnits.Count; i++)
            {
                world.AddUnit(blueUnits[i]);
            }
        }
    }
}
