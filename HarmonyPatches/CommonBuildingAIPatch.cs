using ColossalFramework;
using CombinedAIS.Utils;
using HarmonyLib;


namespace CombinedAIS.HarmonyPatches
{
    [HarmonyPatch(typeof(CommonBuildingAI))]
    public static class CommonBuildingAIPatch
    {
        [HarmonyPatch(typeof(CommonBuildingAI), "ReplaceVariation")]
        [HarmonyPostfix]
        public static void ReplaceVariation(ushort buildingID, Building.Flags2 variation)
        {
            ref Building data = ref Singleton<BuildingManager>.instance.m_buildings.m_buffer[buildingID];
            HotelUnitsUtil.UpdateVariationRooms(ref data);
            if (data.Info.m_buildingAI is HotelAI hotelAI)
            {
                HotelUnitsUtil.UpdateRooms(buildingID, ref data, hotelAI);
            }
        }

        [HarmonyPatch(typeof(CommonBuildingAI), "GetSelectedVariation")]
        [HarmonyPostfix]
        public static void GetSelectedVariation(ushort buildingID, ref Building.Flags2 __result)
        {
            ref Building data = ref Singleton<BuildingManager>.instance.m_buildings.m_buffer[buildingID];
            HotelUnitsUtil.UpdateVariationRooms(ref data);
        }
    }
}
