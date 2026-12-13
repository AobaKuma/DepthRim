using Verse;

namespace DepthRim
{
    /// <summary>
    /// 標記種族是水生動物（DR_Animals_Races.xml）：跟魚一樣不溺水、不涉水、不受水壓，離水會窒息（<see cref="FishHabitat.IsAquatic"/>）。
    /// 給不是通用魚（沒有 <see cref="CompFishCatch"/>、死後留屍體）的海洋動物用。
    /// </summary>
    public class AquaticAnimalExtension : DefModExtension
    {
    }
}
