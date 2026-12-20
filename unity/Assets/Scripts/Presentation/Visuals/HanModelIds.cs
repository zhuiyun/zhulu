namespace Zhulu.Presentation
{
    public static class HanModelIds
    {
        public static string Resolve(string kind, bool civilian) =>
            kind=="builder" && civilian ? "C_farmer" : "K_"+kind;

        public static string Building(string kind, int level) =>
            kind != "base" ? kind : level >= 3 ? "base3" : level >= 2 ? "base2" : "base";
    }
}
