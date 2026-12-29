using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 珊瑚的顏色：貼圖是白底，遊戲內依個體從這份清單挑一組上色。
    /// 由 thingIDNumber 決定，不必存檔，讀檔後不變；清單改了，既有的珊瑚也會跟著換色。
    /// </summary>
    public class CoralColorExtension : DefModExtension
    {
        public List<CoralColors> options = new List<CoralColors>();

        /// <summary>
        /// 複合珊瑚礁的礁岩，畫在珊瑚下面，變體和珊瑚對應。單獨一張圖是因為下緣要淡入地面：
        /// 支援遮罩的著色器都不能半透明（CutoutComplexBlend 會把遮罩直接畫成顏色），Transparent 又不支援遮罩。
        /// </summary>
        public GraphicData rock;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (options.NullOrEmpty())
            {
                yield return "CoralColorExtension has no options";
            }
        }

        public static CoralColors For(Thing t)
        {
            List<CoralColors> options = t.def.GetModExtension<CoralColorExtension>()?.options;
            if (options.NullOrEmpty())
            {
                return null;
            }
            // 貼圖變體用 thingIDNumber 取餘數，這裡先打散，顏色才不會和變體綁在一起
            return options[Rand.RangeSeeded(0, options.Count, Gen.HashCombineInt(t.thingIDNumber, 61207))];
        }
    }

    public class CoralColors
    {
        /// <summary>整張圖的顏色；有遮罩時是紅色區域。</summary>
        public Color color = Color.white;

        /// <summary>遮罩綠色區域的顏色（只有複合珊瑚礁用）。</summary>
        public Color colorTwo = Color.white;
    }

    /// <summary>
    /// 單株珊瑚：白底貼圖，每株的顏色略有不同。
    /// 原版植物用的 CutoutPlant 著色器不看材質顏色，頂點色也被拿去存風吹的強度，所以換成 Cutout（Def 的 shaderType）、
    /// 自己印網格並用頂點色上色。大小、位移、翻轉與挑變體的方式和 <c>Plant.Print</c> 相同；只支援 maxMeshCount 1，不隨風擺動、沒有積雪。
    /// </summary>
    public class Plant_Coral : Plant
    {
        public override Color DrawColor
        {
            get => CoralColorExtension.For(this)?.color ?? base.DrawColor;
            set => base.DrawColor = value;
        }

        public override void Print(SectionLayer layer)
        {
            Rand.PushState(Position.GetHashCode());
            float scale = def.plant.visualSizeRange.LerpThroughRange(growthInt);
            Vector3 center = this.TrueCenter() + Gen.RandomHorizontalVector(0.05f);
            center.z = Mathf.Max(center.z, Position.z + scale / 2f);
            bool flip = Rand.Bool;
            Material material = Graphic is Graphic_Random random
                ? random.SubGraphicAtIndex(Rand.Range(0, random.SubGraphicsCount)).MatSingle
                : Graphic.MatSingleFor(this);
            Graphic.TryGetTextureAtlasReplacementInfo(material, def.category.ToAtlasGroup(), flip, true, out material, out Vector2[] uvs, out Color32 color);
            for (int i = 0; i < vertexColors.Length; i++)
            {
                vertexColors[i] = color;
            }
            Printer_Plane.PrintPlane(layer, center, Vector2.one * def.graphicData.drawSize.x * scale, material, 0f, flip, uvs, vertexColors, 0.1f, this.HashOffset() % 1024);
            Rand.PopState();
        }

        private static readonly Color32[] vertexColors = new Color32[4];
    }

    /// <summary>複合珊瑚礁（2×2、3×3）：礁岩用貼圖原色，兩種珊瑚各自上色。海底採樣器可以採樣。</summary>
    public class Building_CoralReef : Building
    {
        public override Color DrawColor
        {
            get => CoralColorExtension.For(this)?.color ?? base.DrawColor;
            set => base.DrawColor = value;
        }

        public override Color DrawColorTwo => CoralColorExtension.For(this)?.colorTwo ?? base.DrawColorTwo;

        public override void Print(SectionLayer layer)
        {
            def.GetModExtension<CoralColorExtension>()?.rock?.Graphic.Print(layer, this, 0f);
            base.Print(layer);
        }
    }

    /// <summary>原版 <see cref="Graphic_Random"/> 換色時會丟掉第二色；這個版本保留，供有遮罩的隨機貼圖使用。</summary>
    public class Graphic_RandomTwoColor : Graphic_Random
    {
        public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
        {
            return GraphicDatabase.Get<Graphic_RandomTwoColor>(path, newShader, drawSize, newColor, newColorTwo, data);
        }
    }
}
