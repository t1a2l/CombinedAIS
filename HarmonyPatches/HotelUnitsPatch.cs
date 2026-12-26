using ColossalFramework;
using CombinedAIS.Utils;
using HarmonyLib;
using UnityEngine;

namespace CombinedAIS.HarmonyPatches
{
    /// <summary>
    /// Gives every hotel guest a citizen unit of their own, instead of the 5 guests per unit of the base game.
    /// </summary>
    [HarmonyPatch]
    public static class HotelUnitsPatch
    {
        // The game divides the hotel count by 5, so 5 times the rooms gives one unit per room
        [HarmonyPatch(typeof(CitizenManager), "CreateUnits")]
        [HarmonyPrefix]
        public static void CreateUnits(ushort building, ref int hotelCount)
        {
            if (hotelCount > 0 && HotelUnitsUtil.IsHotel(building))
            {
                hotelCount *= HotelUnitsUtil.GuestsPerVanillaUnit;
            }
        }

        // The game does not subtract the existing hotel units here, so every load adds more units to every hotel
        [HarmonyPatch(typeof(BuildingAI), "EnsureCitizenUnits")]
        [HarmonyPrefix]
        public static void EnsureCitizenUnits(BuildingAI __instance, ref Building data, ref int hotelCount)
        {
            if (hotelCount > 0 && __instance is HotelAI)
            {
                hotelCount = Mathf.Max(0, hotelCount - HotelUnitsUtil.CountHotelUnits(data.m_citizenUnits));
            }
        }

        // New tourists from outside connections
        [HarmonyPatch(typeof(Building), "GetNotFullCitizenUnit")]
        [HarmonyPrefix]
        public static bool GetNotFullCitizenUnit(ref Building __instance, CitizenUnit.Flags flag, ref uint __result)
        {
            if (flag != CitizenUnit.Flags.Hotel)
            {
                return true;
            }

            BuildingInfo info = __instance.Info;
            if (info == null || info.m_buildingAI is not HotelAI hotelAI)
            {
                return true;
            }

            // 0 when the hotel is full, guests never share a unit
            __result = HotelRoomTypes.FindRoom(ref __instance, hotelAI, true, Citizen.Wealth.Low);
            return false;
        }

        // Guests that check in without a given unit, for example from Real Time
        [HarmonyPatch(typeof(Citizen), "AddToUnits")]
        [HarmonyPrefix]
        public static bool AddToUnits(uint citizenID, uint units, CitizenUnit.Flags flag, ref bool __result)
        {
            if (flag != CitizenUnit.Flags.Hotel || units == 0)
            {
                return true;
            }

            CitizenManager instance = Singleton<CitizenManager>.instance;
            CitizenUnit[] buffer = instance.m_units.m_buffer;
            ushort hotel = buffer[units].m_building;
            if (!HotelUnitsUtil.IsHotel(hotel))
            {
                return true;
            }

            ref Building data = ref Singleton<BuildingManager>.instance.m_buildings.m_buffer[hotel];
            uint unit = HotelRoomTypes.FindRoom(ref data, (HotelAI)data.Info.m_buildingAI, false, instance.m_citizens.m_buffer[citizenID].WealthLevel);
            if (unit != 0)
            {
                buffer[unit].m_citizen0 = citizenID;
            }

            __result = unit != 0;
            return false;
        }

        // Runs after the HotelAIPatch postfixes, which can change the number of rooms
        [HarmonyPatch(typeof(HotelAI), "CreateBuilding")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        public static void CreateBuilding(HotelAI __instance, ushort buildingID, ref Building data)
        {
            HotelUnitsUtil.EnsureHotelUnits(buildingID, ref data, __instance.m_rooms);
            HotelRoomTypes.AssignRoomTypes(ref data, __instance);
        }

        // Guests of existing saves
        [HarmonyPatch(typeof(HotelAI), "BuildingLoaded")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        public static void BuildingLoaded(HotelAI __instance, ushort buildingID, ref Building data)
        {
            HotelUnitsUtil.UpdateRooms(buildingID, ref data, __instance);
        }

        // Another city hotel with a different variation can have changed the number of rooms
        [HarmonyPatch(typeof(HotelAI), "SimulationStepActive")]
        [HarmonyPrefix]
        public static void SimulationStepActivePrefix(ref Building buildingData) => HotelUnitsUtil.UpdateVariationRooms(ref buildingData);

        // Every room type has its own number of rooms on offer
        [HarmonyPatch(typeof(HotelAI), "SimulationStepActive")]
        [HarmonyPostfix]
        public static void SimulationStepActive(HotelAI __instance, ushort buildingID, ref Building buildingData)
        {
            if ((buildingData.m_problems & Notification.Problem1.TurnedOff).IsNotNone)
            {
                return;
            }

            HotelRoomTypes.RoomStats stats = HotelRoomTypes.GetRoomStats(ref buildingData, __instance);
            if (stats.AllTotal == 0)
            {
                HotelRoomTypes.AssignRoomTypes(ref buildingData, __instance);
                stats = HotelRoomTypes.GetRoomStats(ref buildingData, __instance);
            }

            buildingData.m_roomMax = (ushort)stats.AllOpen;
            HotelUnitsUtil.CheckCrowdedHotel(buildingID, ref buildingData);
        }

        // Guests that lose their room look for another hotel. When the whole hotel closes, the game handles its guests
        [HarmonyPatch(typeof(HotelAI), "MoveGuestAway")]
        [HarmonyPrefix]
        public static bool MoveGuestAway(HotelAI __instance, ushort buildingID, ref Building data, int max)
        {
            if (max == int.MaxValue)
            {
                return true;
            }

            HotelUnitsUtil.MoveGuestsToNewHotels(buildingID, ref data, __instance, max);
            return false;
        }
    }
}
