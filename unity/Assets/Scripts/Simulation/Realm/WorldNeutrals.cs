namespace Zhulu.Simulation
{
    // Zero is the default in old saves, LAN games and player armies.
    public enum NeutralRole
    {
        None, TigerChief, BanditArcher, Raider, Guard, Merchant, Scholar
    }

    public static class WorldNeutrals
    {
        public static NeutralRole Defender(WorldSite site,int slot) => site switch
        {
            WorldSite.Mountain or WorldSite.Stronghold => slot==0 ? NeutralRole.TigerChief :
                slot%3==1 ? NeutralRole.BanditArcher : NeutralRole.Raider,
            WorldSite.Bandits or WorldSite.Pirates or WorldSite.Uprising or WorldSite.Revolt =>
                slot==0 ? NeutralRole.TigerChief : slot%3==2 ? NeutralRole.BanditArcher : NeutralRole.Raider,
            _ => NeutralRole.Guard
        };

        public static NeutralRole Resident(WorldSite site) => site switch
        {
            WorldSite.Market or WorldSite.Mine or WorldSite.Ferry or WorldSite.Lumber => NeutralRole.Merchant,
            WorldSite.City or WorldSite.Ruins or WorldSite.Village or WorldSite.Farm or
                WorldSite.Stable or WorldSite.Nomads or WorldSite.Refugees => NeutralRole.Scholar,
            _ => NeutralRole.None
        };

        static readonly string[] Titles={"","虎皮寨主","山贼弓手","蒙面劫匪","持盾枪兵","行商","游方谋士"};
        public static string Title(NeutralRole role) => Titles[(int)role];

        public static float WalkRate(NeutralRole role) => RealmState.MovementRate * (role switch
        {
            NeutralRole.TigerChief => .90f, NeutralRole.BanditArcher => 1.08f,
            NeutralRole.Raider => 1.13f, NeutralRole.Guard => 1f,
            NeutralRole.Merchant => .91f, NeutralRole.Scholar => .87f,
            _ => 1f
        });

        public static string Card(NeutralRole role) => role switch
        {
            NeutralRole.BanditArcher => "bow", NeutralRole.Guard => "pike", _ => "guard"
        };
    }
}
