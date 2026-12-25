namespace Zhulu.Simulation
{
    // Zero is the default in old saves, LAN games and player armies.
    public enum NeutralRole
    {
        None, TigerChief, BanditArcher, OutlawQueen, Raider, Commander, Guard,
        Merchant, Herbalist, Fisher, Woodcutter, Huntress, Scholar
    }

    public static class WorldNeutrals
    {
        public static NeutralRole Defender(WorldSite site,int slot) => site switch
        {
            WorldSite.Mountain or WorldSite.Stronghold => slot==0 ? NeutralRole.TigerChief :
                slot%3==1 ? NeutralRole.BanditArcher : NeutralRole.Raider,
            WorldSite.Bandits or WorldSite.Pirates or WorldSite.Uprising or WorldSite.Revolt =>
                slot==0 ? NeutralRole.OutlawQueen : slot%3==2 ? NeutralRole.BanditArcher : NeutralRole.Raider,
            WorldSite.City or WorldSite.Pass or WorldSite.Remnants when slot==0 => NeutralRole.Commander,
            _ => NeutralRole.Guard
        };

        public static NeutralRole Resident(WorldSite site) => site switch
        {
            WorldSite.Market or WorldSite.Mine => NeutralRole.Merchant,
            WorldSite.Village or WorldSite.Farm or WorldSite.Refugees => NeutralRole.Herbalist,
            WorldSite.Ferry => NeutralRole.Fisher,
            WorldSite.Lumber => NeutralRole.Woodcutter,
            WorldSite.Stable or WorldSite.Nomads => NeutralRole.Huntress,
            WorldSite.City or WorldSite.Ruins => NeutralRole.Scholar,
            _ => NeutralRole.None
        };

        static readonly string[] Titles={"","虎皮寨主","山贼弓手","女匪首","蒙面劫匪","守城统领","持盾枪兵",
            "行商","采药女","渔翁","樵夫","女猎人","游方谋士"};
        public static string Title(NeutralRole role) => Titles[(int)role];

        public static float WalkRate(NeutralRole role) => RealmState.MovementRate * (role switch
        {
            NeutralRole.TigerChief => .90f, NeutralRole.BanditArcher => 1.08f,
            NeutralRole.OutlawQueen => 1.04f, NeutralRole.Raider => 1.13f,
            NeutralRole.Commander => .95f, NeutralRole.Guard => 1f,
            NeutralRole.Merchant => .91f, NeutralRole.Herbalist => .98f,
            NeutralRole.Fisher => .97f, NeutralRole.Woodcutter => .92f,
            NeutralRole.Huntress => 1.16f, NeutralRole.Scholar => .87f,
            _ => 1f
        });

        public static string Card(NeutralRole role) => role switch
        {
            NeutralRole.BanditArcher => "bow", NeutralRole.Guard => "pike", _ => "guard"
        };
    }
}
