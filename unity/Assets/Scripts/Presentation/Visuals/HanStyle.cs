using UnityEngine;

namespace Zhulu.Presentation
{
    // Preserve the faction keys used by saved games, AI preferences and unit unlocks.
    public static class HanStyle
    {
        private static readonly (string Before,string After)[] Names =
        {
            ("河冠", "曹魏"), ("赤岩", "蜀汉"), ("雾港", "东吴"), ("长原", "群雄"),
            ("千桥会", "荆州商会"), ("白塔院", "太学"), ("王国时代", "三国时代"),
            ("主基地", "主城"), ("基地决胜", "破城决胜"), ("平民", "农民"), ("工人", "农民"),
            ("营地", "兵营"), ("工坊", "器械坊"), ("哨所", "望楼"),
            ("宫门卫", "虎贲卫"), ("誓约乐师", "军鼓手"), ("石契营造队", "木牛工匠"),
            ("岩阶向导", "蜀道斥候"), ("潮汐弓团", "江东弓手"), ("联运行商队", "吴郡商队"),
            ("逐风骑卫", "西凉铁骑"), ("换乘驿骑", "白马义从"), ("骑卫", "铁骑"), ("守誓旗手", "掌旗兵"),
            ("千川全境", "九州全境"), ("千川议席","诸侯盟主"), ("议会", "会盟"), ("议题区","争夺地"),
            ("白塔公证","太学立誓"),("旧桥开闸","官渡开闸"),("矿城修路","蜀道通车"),("粮市换约","许都粮契"),
            ("外港复航","江陵复航"),("履约公示","盟书告示"),("工业时代","机关火器"),
            ("卫勤步兵","藤甲卫"),("步枪队","火箭弩手"),("重装护队","铁戟兵"),
            ("通信侦察队","烽燧斥候"),("路网巡查队","巡道使"),
            ("救护队","军医"),("轮值通信队","擂鼓队"),("站务调度队","令旗手"),("工程队","机关匠"),
            ("钟楼卫队","虎豹卫"),("议事传声队","鸣金使"),("炉城机修队","连弩匠"),("矿路巡查队","蜀道游哨"),
            ("港务轮班队","赤壁火弩手"),("驿路勘测队","西凉游骑"),
            ("铁路","驿道"),("列车","驿车"),("车站","驿站"),("火车","驿车"),("基地","主城")
        };

        // These nine labels are exclusive to Industry. Match the longer name
        // before its suffix, including in mixed selection and production messages.
        private static readonly (string Before,string After)[] VehicleNames =
        {
            ("船坞回收队","江东粮队"),("回收队","辎重队"),("移动工务站","木牛流马"),
            ("牵引车组","霹雳车"),("机动接驳队","驿传快骑"),("装甲车组","铁甲骑"),
            ("养路车组","修道匠"),("测绘车组","观星车"),("巡回接驳队","白马驿骑")
        };

        private static bool _industrialVehicles;
        public static bool IndustrialVehicles
        {
            get => _industrialVehicles;
            internal set
            {
                if (_industrialVehicles == value) return;
                _industrialVehicles = value;
                Labels.Clear();
            }
        }

        // Repeated labels dominate IMGUI redraws. Bound the cache because timers,
        // event messages and unit counts keep changing during long wars.
        private static readonly System.Collections.Generic.Dictionary<string,string> Labels =
            new System.Collections.Generic.Dictionary<string,string>(512);

        public static string Text(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            if (Labels.TryGetValue(raw,out string value)) return value;
            string key=raw;
            foreach (var item in Names) raw=raw.Replace(item.Before,item.After);
            if (!IndustrialVehicles)
                foreach (var item in VehicleNames) raw=raw.Replace(item.Before,item.After);
            if(Labels.Count>=512) Labels.Clear();
            Labels[key]=raw;
            return raw;
        }

        public static Color FactionColor(string faction,int side) => faction switch
        {
            "曹魏" or "河冠" => new Color32(58,124,226,255),
            "蜀汉" or "赤岩" => new Color32(37,174,115,255),
            "东吴" or "雾港" => new Color32(227,70,46,255),
            "群雄" or "长原" => new Color32(223,149,43,255),
            _ => side==0 ? new Color32(42,150,181,255) : side==1 ?
                new Color32(218,83,59,255) : new Color32(148,97,164,255)
        };

        // glTFast supports several source shaders. Retain the author's color map
        // and UV transform, share one ink material across all the roofs and trees.
        public static void Paint(GameObject root, Material ink, Color accent, bool town)
        {
            if(root==null || ink==null) return;
            var props=new MaterialPropertyBlock();
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++)
                {
                    Material source=materials[i];
                    if(source==null || source==ink) continue;
                    string key=source.HasProperty("baseColorTexture") ? "baseColorTexture" :
                        source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
                    Texture texture=key==null ? null : source.GetTexture(key);
                    // Some imported buildings use a separate flat material for each painted face.
                    // Preserve the author's palette as well as any atlas. Non-town scenery keeps
                    // its previous texture-only path, including its transparent materials.
                    string tint=source.HasProperty("baseColorFactor") ? "baseColorFactor" :
                        source.HasProperty("_BaseColor") ? "_BaseColor" : source.HasProperty("_Color") ? "_Color" : null;
                    if(texture==null && (!town || tint==null)) continue;
                    Color color=town && tint!=null ? source.GetColor(tint) : Color.white;
                    if(color.a<.99f) continue;
                    Vector2 scale=texture!=null ? source.GetTextureScale(key) : Vector2.one;
                    Vector2 offset=texture!=null ? source.GetTextureOffset(key) : Vector2.zero;
                    props.Clear();
                    props.SetTexture("_BaseMap",texture!=null ? texture : Texture2D.whiteTexture);
                    props.SetColor("_SourceTint",color);
                    props.SetVector("_BaseMap_ST",new Vector4(scale.x,scale.y,offset.x,offset.y));
                    props.SetColor("_Lacquer",accent);
                    props.SetFloat("_Village",town ? 1 : 0);
                    materials[i]=ink;
                    renderer.SetPropertyBlock(props,i);
                }
                renderer.sharedMaterials=materials;
            }
        }
    }
}
