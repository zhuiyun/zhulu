using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public static class HanModelIds
    {
        // A different appearance never changes a card, movement role or save key.
        public static string Unit(SimUnit unit, Era era) =>
            Resolve(unit.Kind, era, unit.Name == "农民", HanStyle.IndustrialVehicles);

        public static string Resolve(string kind, Era era, bool civilian, bool industrial)
        {
            if (kind == "builder" && civilian) return "C_farmer";
            if (era != Era.Industry) return "K_" + kind;
            if (industrial && kind is "cavalry" or "breaker" or "road" or "courier" or
                "relay" or "watch" or "wagon" or "porter" or "merchant") return "I_" + kind;
            return "F_" + kind;
        }

        public static string Building(string kind, int level) =>
            kind != "base" ? kind : level >= 3 ? "base3" : level >= 2 ? "base2" : "base";
    }
}
