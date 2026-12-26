using ColossalFramework;
using CombinedAIS.UI;
using CombinedAIS.Utils;
using HarmonyLib;

namespace CombinedAIS.HarmonyPatches
{
    /// <summary>
    /// Guests pay the price of their room type, and their wealth matches the room.
    /// </summary>
    [HarmonyPatch]
    public static class HotelRoomTypesPatch
    {
        [HarmonyPatch(typeof(HotelAI), "GetIncome")]
        [HarmonyPostfix]
        public static void GetIncome(HotelAI __instance, ref Building buildingData, ref int __result)
        {
            if (__result > 0)
            {
                __result = HotelRoomTypes.GetRoomStats(ref buildingData, __instance).Income;
            }
        }

        // Runs before the Real Time prefix, which replaces the method
        [HarmonyPatch(typeof(Citizen), "SetHotel")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        public static void SetHotelPrefix(uint citizenID, out Citizen.Wealth __state)
        {
            __state = Singleton<CitizenManager>.instance.m_citizens.m_buffer[citizenID].WealthLevel;
        }

        // The game gives every guest the wealth of the hotel class
        [HarmonyPatch(typeof(Citizen), "SetHotel")]
        [HarmonyPostfix]
        public static void SetHotelPostfix(uint citizenID, uint unitID, Citizen.Wealth __state)
        {
            CitizenManager instance = Singleton<CitizenManager>.instance;
            ushort hotel = instance.m_citizens.m_buffer[citizenID].m_hotelBuilding;
            if (!HotelUnitsUtil.IsHotel(hotel))
            {
                return;
            }

            uint unit = unitID != 0 ? unitID : Singleton<BuildingManager>.instance.m_buildings.m_buffer[hotel].FindCitizenUnit(CitizenUnit.Flags.Hotel, citizenID);
            int roomType = unit != 0 ? HotelRoomTypes.GetRoomType(ref instance.m_units.m_buffer[unit]) : HotelRoomTypes.None;
            if (roomType == HotelRoomTypes.None)
            {
                return;
            }

            // New tourists arrive with a booked unit. Tourists from the city keep their wealth in a cheaper room
            Citizen.Wealth roomWealth = HotelRoomTypes.GetWealth(roomType);
            instance.m_citizens.m_buffer[citizenID].WealthLevel = unitID != 0 || roomWealth > __state ? roomWealth : __state;
        }

        [HarmonyPatch(typeof(HotelWorldInfoPanel), "UpdateBindings")]
        [HarmonyPostfix]
        public static void UpdateBindings(HotelWorldInfoPanel __instance, InstanceID ___m_InstanceID, ref float ___m_baseHeight)
        {
            HotelRoomTypesPanel.Refresh(__instance.component, ___m_InstanceID.Building, ref ___m_baseHeight);
        }
    }
}
