using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Presentation
{
    // The GLBs are shared by all armies. Cache one material per outfit and
    // banner colour, never modify the imported material or duplicate a texture.
    internal sealed class UnitWardrobe
    {
        private readonly Material _template;
        private readonly Dictionary<(Material, Color32), Material> _variants = new();

        public UnitWardrobe(Material template) => _template = template;

        public void Apply(GameObject model, Color banner)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var source = slots[i];
                    if (source == null || source.shader == _template.shader) continue;
                    var key = (source, (Color32)banner);
                    if (!_variants.TryGetValue(key, out var ink))
                    {
                        ink = Create(source, banner);
                        _variants.Add(key, ink);
                    }
                    slots[i] = ink;
                }
                renderer.sharedMaterials = slots;
            }
        }

        private Material Create(Material source, Color banner)
        {
            var ink = new Material(_template) { name = "Han " + source.name };
            // glTFast copies the doubleSided flag here. Hair, hems and bows
            // have single-sheet surfaces which need both sides to be visible.
            ink.SetFloat("_Cull", source.doubleSidedGI ? 0 : 2);
            string map = source.HasProperty("baseColorTexture") ? "baseColorTexture" :
                source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
            if (map != null && source.GetTexture(map) is Texture atlas)
            {
                ink.SetTexture("_BaseMap", atlas);
                ink.SetTextureScale("_BaseMap", source.GetTextureScale(map));
                ink.SetTextureOffset("_BaseMap", source.GetTextureOffset(map));
            }
            string factor = source.HasProperty("baseColorFactor") ? "baseColorFactor" :
                source.HasProperty("_BaseColor") ? "_BaseColor" : source.HasProperty("_Color") ? "_Color" : null;
            ink.SetColor("_Pigment", factor != null ? source.GetColor(factor) : Color.white);
            ink.SetColor("_Banner", banner);
            string name = source.name.ToLowerInvariant();

            // On each head atlas: midpoint of the eyes, then half of the
            // eye-to-eye spacing in U and V. The farmer's atlas is 2:1.
            if (name.Contains("male_head_1"))
                ink.SetVector("_Portrait", new Vector4(.625f, .24414f, .01611f, .03223f));
            else if (name.Contains("male_head_2"))
                ink.SetVector("_Portrait", new Vector4(.875f, .74414f, .01611f, .03223f));
            else if (name.StartsWith("face_a"))
                ink.SetVector("_Portrait", new Vector4(.8125f, .39160f, .021f, .021f));
            else if (name == "skin")
            {
                // The pikeman's UV seam runs down the nose. Reflect both
                // halves about the back of the head before painting details.
                ink.SetVector("_Portrait", new Vector4(.191f, .803f, .036f, .036f));
                ink.SetFloat("_FaceFold", .787f);
            }

            Color dye = banner;
            float strength = 0f;
            Color32 brass = new Color32(245, 176, 65, 255);
            Color32 inkBlack = new Color32(36, 30, 46, 255);
            if (name.Contains("armor") || name.StartsWith("lamellar_") ||
                name.StartsWith("lacquer_red") || name.StartsWith("cloth_red") ||
                name.StartsWith("caparison") || name == "grey" || name == "badge")
                strength = .92f;
            else if (name.StartsWith("gilt") || name.StartsWith("brass") ||
                name.StartsWith("obi_") || name.StartsWith("splint") || name == "main")
            {
                dye = brass;
                strength = .84f;
            }
            else if (name.Contains("male_hair") || name.StartsWith("main_dark") || name == "boots")
            {
                dye = inkBlack;
                strength = 1;
            }
            else if (name.StartsWith("skin"))
            {
                dye = new Color32(253, 184, 127, 255);
                strength = name == "skin" ? 1f : .52f;
            }
            else if (name.StartsWith("timber"))
            {
                dye = new Color32(142, 74, 36, 255);
                strength = .95f;
            }

            ink.SetColor("_Dye", dye);
            ink.SetFloat("_DyeStrength", strength);
            return ink;
        }

        public void Release()
        {
            foreach (var ink in _variants.Values) Object.Destroy(ink);
            _variants.Clear();
        }
    }
}
