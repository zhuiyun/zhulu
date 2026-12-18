using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // A playable starting position. Once created it follows standard Points
        // rules, including fog, production, casualties, orders and enemy AI.
        public void CreateCommandDrill()
        {
            CreateMatch(new MatchConfig {
                Map = MapKind.River, Era = Era.Kingdom, Mode = MatchMode.Points,
                Seed = 2720, InitialArmy = 60, Difficulty = 1, AiMask = 2
            });
            State.Units.RemoveAll(u => u.Side == 0 && u.Role != UnitRole.Builder);
            if (!FindAutomaticSite(0, "camp", 0, out var site))
                throw new InvalidOperationException("演练地图缺少第二座军营的建造位置");
            CreateStronghold(0, "camp", site);

            int bridge = Map.CrossingFor(1);
            var shields = new List<SimUnit>();
            var bows = new List<SimUnit>();
            var reserves = new List<SimUnit>();
            for (int i = 0; i < 24; i++)
                shields.Add(SpawnUnit(0, "guard", new Vec2(22 - i / 8, bridge - 4 + i % 8)));
            for (int i = 0; i < 16; i++)
                bows.Add(SpawnUnit(0, "bow", new Vec2(18 - i / 8, bridge - 4 + i % 8)));
            for (int i = 0; i < 12; i++)
                reserves.Add(SpawnUnit(0, i < 10 ? "cavalry" : "guard", new Vec2(15 - i / 3, bridge + 5 + i % 3)));
            SpawnUnit(0, "ram", new Vec2(20, bridge + 5));
            SpawnUnit(0, "gunboat", new Vec2(27, bridge - 8));
            SaveRoster(0, 0, shields, false);
            SaveRoster(0, 1, bows, false);
            SaveRoster(0, 2, reserves, false);

            // Leave six recoverable positions and two living wounded soldiers.
            foreach (int i in new[] { 1, 6, 10, 13, 16, 23 }) shields[i].Hp = 0;
            foreach (int i in new[] { 17, 22 }) shields[i].Hp *= .2;

            // Reposition the AI's own vanguard. Their ordinary attacks on the
            // outlying mine create a second front without scripting any alerts.
            int sent = 0;
            foreach (var u in State.Units)
                if (u.Side == 1 && u.Kind == "guard" && sent < 9)
                {
                    u.Pos = u.Post = new Vec2(25 + sent / 3, bridge - 1 + sent % 3);
                    sent++;
                }
            var mine = Plots(0, true)[1];
            var raider = State.Units.Find(u => u.Side == 1 && u.Kind == "scout");
            raider.Pos = raider.Post = new Vec2(mine.X + 2.5, mine.Y);

            IndexTroops();
            RecordVacancies();
            State.Units.RemoveAll(u => u.Hp <= 0);
            Array.Clear(State.ExploredBits, 0, State.ExploredBits.Length);
            RefreshVision();

            State.Players[0].Food = 800 + FordEconomySim.GetCard(State, "guard").FoodCost;
            string error = PreviewReplenish(0, 0, "guard", 1, out var first);
            if (error == "") error = SubmitReplenish(0, first, true);
            if (error != "") throw new InvalidOperationException(error);
        }
    }
}
