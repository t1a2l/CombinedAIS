using System.Collections.Generic;
using ColossalFramework;
using CombinedAIS.HarmonyPatches;
using UnityEngine;

namespace CombinedAIS.Utils
{
    /// <summary>
    /// Helpers for hotels where every guest gets a citizen unit of their own.
    /// </summary>
    public static class HotelUnitsUtil
    {
        public const int GuestsPerVanillaUnit = 5;

        // The free rooms of the hotels are not saved, every hotel needs a simulation step to know them again
        private const int StepsBeforeMovingGuests = 3;

        private static readonly Dictionary<ushort, int> CrowdedHotels = [];

        public static void ClearCrowdedHotels()
        {
            lock (CrowdedHotels)
            {
                CrowdedHotels.Clear();
            }
        }

        public static void AddCrowdedHotel(ushort buildingID)
        {
            lock (CrowdedHotels)
            {
                CrowdedHotels[buildingID] = StepsBeforeMovingGuests;
            }
        }

        public static bool IsHotel(ushort buildingID)
        {
            if (buildingID == 0)
            {
                return false;
            }

            BuildingInfo info = Singleton<BuildingManager>.instance.m_buildings.m_buffer[buildingID].Info;
            return info != null && info.m_buildingAI is HotelAI;
        }

        /// <summary>
        /// Sets the rooms of the City Hotel for the selected variation: 60 for the low ones and 108 for the high ones.
        /// All the city hotels share one AI, so this has to run again for every hotel before its rooms are used.
        /// </summary>
        public static void UpdateVariationRooms(ref Building data)
        {
            if (data.Info == null || data.Info.m_buildingAI is not HotelAI hotelAI || !Settings.HotelsDLCRealisticData.value || !data.Info.name.Contains("City Hotel"))
            {
                return;
            }

            if ((data.m_flags2 & (Building.Flags2.SubmeshVariation1 | Building.Flags2.SubmeshVariation3)) != 0)
            {
                hotelAI.m_rooms = 60;
            }
            else if ((data.m_flags2 & (Building.Flags2.SubmeshVariation2 | Building.Flags2.SubmeshVariation4)) != 0)
            {
                hotelAI.m_rooms = 108;
            }
            else
            {
                return;
            }

            hotelAI.m_maintenanceCost = InitializePrefabBuildingPatch.CalculateMaintenanceUnits(hotelAI.m_rooms, hotelAI.m_minRoomCost);
        }

        /// <summary>
        /// Gives the hotel a unit for every room and sets the room types. Guests without a room of their own
        /// move to a free room, or to another hotel when there is none.
        /// </summary>
        public static void UpdateRooms(ushort buildingID, ref Building data, HotelAI hotelAI)
        {
            EnsureHotelUnits(buildingID, ref data, hotelAI.m_rooms);
            HotelRoomTypes.AssignRoomTypes(ref data, hotelAI);
            if (!SpreadGuests(ref data))
            {
                AddCrowdedHotel(buildingID);
            }
        }

        public static int CountHotelUnits(uint firstUnit)
        {
            CitizenManager instance = Singleton<CitizenManager>.instance;
            int count = 0;
            int num = 0;
            for (uint unit = firstUnit; unit != 0 && num < instance.m_units.m_size; unit = instance.m_units.m_buffer[unit].m_nextUnit, num++)
            {
                if ((instance.m_units.m_buffer[unit].m_flags & CitizenUnit.Flags.Hotel) != 0)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// Adds hotel units until the hotel has one for every room.
        /// </summary>
        public static void EnsureHotelUnits(ushort buildingID, ref Building data, int rooms)
        {
            if ((data.m_flags & (Building.Flags.Abandoned | Building.Flags.Collapsed)) != 0)
            {
                return;
            }

            int missing = rooms - CountHotelUnits(data.m_citizenUnits);
            if (missing <= 0)
            {
                return;
            }

            CitizenManager instance = Singleton<CitizenManager>.instance;
            uint lastUnit = 0u;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < instance.m_units.m_size; unit = instance.m_units.m_buffer[unit].m_nextUnit, num++)
            {
                lastUnit = unit;
            }

            // The CreateUnits patch makes one unit for every room
            if (instance.CreateUnits(out uint firstUnit, ref Singleton<SimulationManager>.instance.m_randomizer, buildingID, 0, 0, 0, 0, 0, 0, missing))
            {
                if (lastUnit != 0)
                {
                    instance.m_units.m_buffer[lastUnit].m_nextUnit = firstUnit;
                }
                else
                {
                    data.m_citizenUnits = firstUnit;
                }
            }
        }

        /// <summary>
        /// Moves guests that share a unit to empty rooms of the same hotel that suit their wealth, so that every guest has their own room.
        /// Returns false when some guests still share, because the hotel has no empty unit left.
        /// </summary>
        public static bool SpreadGuests(ref Building data)
        {
            CitizenManager instance = Singleton<CitizenManager>.instance;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < instance.m_units.m_size; unit = instance.m_units.m_buffer[unit].m_nextUnit, num++)
            {
                if ((instance.m_units.m_buffer[unit].m_flags & CitizenUnit.Flags.Hotel) == 0)
                {
                    continue;
                }

                // Units without a room type are not rooms, all their guests have to move
                bool hasGuest = HotelRoomTypes.GetRoomType(ref instance.m_units.m_buffer[unit]) == HotelRoomTypes.None;
                for (int i = 0; i < GuestsPerVanillaUnit; i++)
                {
                    uint citizen = instance.m_units.m_buffer[unit].GetCitizen(i);
                    if (citizen == 0)
                    {
                        continue;
                    }

                    if (!hasGuest)
                    {
                        hasGuest = true;
                        continue;
                    }

                    Citizen.Wealth wealth = instance.m_citizens.m_buffer[citizen].WealthLevel;
                    uint emptyUnit = HotelRoomTypes.FindEmptyRoom(data.m_citizenUnits, wealth);
                    if (emptyUnit == 0)
                    {
                        return false;
                    }

                    instance.m_citizens.m_buffer[citizen].RemoveFromUnit(citizen, ref instance.m_units.m_buffer[unit]);
                    instance.m_citizens.m_buffer[citizen].AddToUnit(citizen, ref instance.m_units.m_buffer[emptyUnit]);

                    // The same as for a new booking, guests in a better room count as wealthier
                    Citizen.Wealth roomWealth = HotelRoomTypes.GetWealth(HotelRoomTypes.GetRoomType(ref instance.m_units.m_buffer[emptyUnit]));
                    if (roomWealth > wealth)
                    {
                        instance.m_citizens.m_buffer[citizen].WealthLevel = roomWealth;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Moves the guests without a unit of their own to other hotels, once the other hotels know their free rooms.
        /// </summary>
        public static void CheckCrowdedHotel(ushort buildingID, ref Building data)
        {
            lock (CrowdedHotels)
            {
                if (!CrowdedHotels.TryGetValue(buildingID, out int steps))
                {
                    return;
                }

                if (steps > 1)
                {
                    CrowdedHotels[buildingID] = steps - 1;
                    return;
                }

                CrowdedHotels.Remove(buildingID);
            }

            if (SpreadGuests(ref data))
            {
                return;
            }

            CitizenManager instance = Singleton<CitizenManager>.instance;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < instance.m_units.m_size; unit = instance.m_units.m_buffer[unit].m_nextUnit, num++)
            {
                if ((instance.m_units.m_buffer[unit].m_flags & CitizenUnit.Flags.Hotel) == 0)
                {
                    continue;
                }

                // Units without a room type are not rooms, all their guests have to move
                bool hasGuest = HotelRoomTypes.GetRoomType(ref instance.m_units.m_buffer[unit]) == HotelRoomTypes.None;
                for (int i = 0; i < GuestsPerVanillaUnit; i++)
                {
                    uint citizen = instance.m_units.m_buffer[unit].GetCitizen(i);
                    if (citizen == 0)
                    {
                        continue;
                    }

                    if (hasGuest)
                    {
                        MoveGuestToNewHotel(citizen, buildingID, unit);
                    }

                    hasGuest = true;
                }
            }
        }

        /// <summary>
        /// Removes up to the given number of guests from the hotel and sends them to other hotels.
        /// Starts with the room types that have more guests than rooms on offer.
        /// </summary>
        public static void MoveGuestsToNewHotels(ushort buildingID, ref Building data, HotelAI hotelAI, int max)
        {
            HotelRoomTypes.RoomStats stats = HotelRoomTypes.GetRoomStats(ref data, hotelAI);
            for (int roomType = HotelRoomTypes.Standard; roomType <= HotelRoomTypes.Suite; roomType++)
            {
                int tooMany = Mathf.Clamp(stats.Used[roomType] - stats.Open[roomType], 0, max);
                max -= tooMany - MoveGuests(buildingID, ref data, roomType, tooMany);
            }

            for (int roomType = HotelRoomTypes.None; roomType <= HotelRoomTypes.Suite; roomType++)
            {
                max = MoveGuests(buildingID, ref data, roomType, max);
            }
        }

        // Returns how many of the guests were not found
        private static int MoveGuests(ushort buildingID, ref Building data, int roomType, int max)
        {
            CitizenManager instance = Singleton<CitizenManager>.instance;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && max > 0 && num < instance.m_units.m_size; unit = instance.m_units.m_buffer[unit].m_nextUnit, num++)
            {
                if ((instance.m_units.m_buffer[unit].m_flags & CitizenUnit.Flags.Hotel) == 0 || HotelRoomTypes.GetRoomType(ref instance.m_units.m_buffer[unit]) != roomType)
                {
                    continue;
                }

                for (int i = 0; i < GuestsPerVanillaUnit && max > 0; i++)
                {
                    uint citizen = instance.m_units.m_buffer[unit].GetCitizen(i);
                    if (citizen != 0)
                    {
                        MoveGuestToNewHotel(citizen, buildingID, unit);
                        max--;
                    }
                }
            }
            return max;
        }

        /// <summary>
        /// Removes a guest from the hotel and books another hotel for them.
        /// Without a free room in any other hotel the guest has no hotel anymore, and the game decides what they do.
        /// </summary>
        private static void MoveGuestToNewHotel(uint citizenID, ushort buildingID, uint unit)
        {
            CitizenManager instance = Singleton<CitizenManager>.instance;
            ref Citizen citizen = ref instance.m_citizens.m_buffer[citizenID];
            if (citizen.m_hotelBuilding != buildingID)
            {
                citizen.RemoveFromUnit(citizenID, ref instance.m_units.m_buffer[unit]);
                return;
            }

            Citizen.Location location = citizen.CurrentLocation;
            bool isInHotel = location == Citizen.Location.Hotel;
            bool isOnTheWay = location == Citizen.Location.Moving && citizen.m_instance != 0
                && (instance.m_instances.m_buffer[citizen.m_instance].m_flags & CitizenInstance.Flags.TargetIsNode) == 0
                && instance.m_instances.m_buffer[citizen.m_instance].m_targetBuilding == buildingID;

            citizen.ResetHotel(citizenID, unit);

            ushort newHotel = FindHotelWithEmptyRoom(citizen.m_touristType, citizen.WealthLevel, buildingID);
            if (newHotel == 0)
            {
                return;
            }

            citizen.SetHotel(citizenID, newHotel, 0u);
            if (citizen.m_hotelBuilding != newHotel || (!isInHotel && !isOnTheWay))
            {
                return;
            }

            CitizenInfo info = citizen.GetCitizenInfo(citizenID);
            if (info != null && info.m_citizenAI is HumanAI humanAI)
            {
                humanAI.StartMoving(citizenID, ref citizen, buildingID, newHotel);
            }
        }

        private static ushort FindHotelWithEmptyRoom(Citizen.TouristType touristType, Citizen.Wealth wealth, ushort ignoreBuilding)
        {
            FastList<ushort> hotels = Singleton<BuildingManager>.instance.GetServiceBuildings(ItemClass.Service.Hotel);
            if (hotels.m_size == 0)
            {
                return 0;
            }

            Building[] buffer = Singleton<BuildingManager>.instance.m_buildings.m_buffer;
            int start = Singleton<SimulationManager>.instance.m_randomizer.Int32((uint)hotels.m_size);
            for (int i = 0; i < hotels.m_size; i++)
            {
                ushort hotel = hotels.m_buffer[(start + i) % hotels.m_size];
                if (hotel != ignoreBuilding
                    && buffer[hotel].m_accessSegment != 0
                    && (buffer[hotel].m_flags & Building.Flags.Active) != 0
                    && buffer[hotel].Info != null
                    && buffer[hotel].Info.m_buildingAI is HotelAI hotelAI
                    && hotelAI.IsSuitableFor(touristType)
                    && HotelAI.HasEmptyRoom(hotel, ref buffer[hotel])
                    && HotelRoomTypes.FindRoom(ref buffer[hotel], hotelAI, false, wealth) != 0)
                {
                    return hotel;
                }
            }
            return 0;
        }
    }
}
