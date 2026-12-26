using ColossalFramework;
using ColossalFramework.Math;
using CombinedAIS.Utils;
using HarmonyLib;
using UnityEngine;

namespace CombinedAIS.HarmonyPatches
{
    [HarmonyPatch]
    public static class HotelAIPatch
    {
        [HarmonyPatch(typeof(HotelAI), "CreateBuilding")]
        [HarmonyPostfix]
        public static void CreateBuilding(ushort buildingID, ref Building data)
        {
            HotelUnitsUtil.UpdateVariationRooms(ref data);
        }

        [HarmonyPatch(typeof(HotelAI), "BuildingLoaded")]
        [HarmonyPostfix]
        public static void BuildingLoaded(ushort buildingID, ref Building data, uint version)
        {
            HotelUnitsUtil.UpdateVariationRooms(ref data);
        }

        // The upkeep depends on the rooms, and all the city hotels share one AI
        [HarmonyPatch(typeof(HotelAI), "GetExpenses")]
        [HarmonyPrefix]
        public static void GetExpenses(ref Building buildingData) => HotelUnitsUtil.UpdateVariationRooms(ref buildingData);

        [HarmonyPatch(typeof(HotelAI), "GetBaseColor")]
        [HarmonyPrefix]
        public static bool GetBaseColor(HotelAI __instance, ushort buildingID, ref Building data, ref Color __result)
        {
            if(data.Info.m_class.m_service == ItemClass.Service.Monument || data.Info.m_class.m_service == ItemClass.Service.Beautification)
            {
                if (__instance.m_info.m_useColorVariations)
                {
                    __result = new Randomizer(buildingID).Int32(4u) switch
                    {
                        0 => __instance.m_info.m_color0,
                        1 => __instance.m_info.m_color1,
                        2 => __instance.m_info.m_color2,
                        3 => __instance.m_info.m_color3,
                        _ => __instance.m_info.m_color0,
                    };
                }
                else
                {
                    __result = __instance.m_info.m_color0;
                }
            }
            else
            {
                __result = Singleton<DistrictManager>.instance.HotelColor;
            }
            return false;
        }

    }
}
