using ColossalFramework;
using UnityEngine;

namespace CombinedAIS.Utils
{
    /// <summary>
    /// The rooms of a hotel are standard, comfort or suite, for guests with low, medium or high wealth.
    /// The type of a room is kept in the goods value of its citizen unit, the game saves it but only uses it for homes.
    /// Hotel units without a type are not rooms, old saves can have more units than rooms.
    /// </summary>
    public static class HotelRoomTypes
    {
        public const int None = 0;
        public const int Standard = 1;
        public const int Comfort = 2;
        public const int Suite = 3;

        // Expensive hotels with a few rooms (villas, cabins) only have suites
        private const int VillaHotelMaxRooms = 60;
        private const int VillaHotelMinRoomCost = 50;

        // Price of every room type compared to the others, the price slider sets the average price of all the rooms
        private static readonly float[] PriceWeights = [0f, 0.7f, 1f, 2f];

        // How strong a high price scares the guests of every room type away
        private static readonly float[] PriceSensitivity = [0f, 1.5f, 1f, 0.5f];

        // Percent of comfort rooms and suites for 1 to 5 stars, the rest are standard rooms
        private static readonly int[] ComfortPercent = [10, 25, 35, 45, 45];
        private static readonly int[] SuitePercent = [0, 0, 10, 20, 35];

        public struct RoomStats
        {
            /// <summary>Rooms, occupied rooms, rooms on offer and price, by room type.</summary>
            public int[] Total;
            public int[] Used;
            public int[] Open;
            public int[] Price;

            public readonly int AllTotal => Total[Standard] + Total[Comfort] + Total[Suite];

            public readonly int AllOpen => Open[Standard] + Open[Comfort] + Open[Suite];

            public readonly int Income => (Used[Standard] * Price[Standard]) + (Used[Comfort] * Price[Comfort]) + (Used[Suite] * Price[Suite]);
        }

        public static int GetRoomType(ref CitizenUnit unit)
        {
            if ((unit.m_flags & CitizenUnit.Flags.Hotel) == 0 || unit.m_goods > Suite)
            {
                return None;
            }

            return unit.m_goods;
        }

        public static Citizen.Wealth GetWealth(int roomType) => roomType switch
        {
            Standard => Citizen.Wealth.Low,
            Comfort => Citizen.Wealth.Medium,
            _ => Citizen.Wealth.High,
        };

        /// <summary>
        /// Sets the type of every room of the hotel, the same hotel always gets the same types.
        /// </summary>
        public static void AssignRoomTypes(ref Building data, HotelAI hotelAI)
        {
            CitizenManager instance = Singleton<CitizenManager>.instance;
            int rooms = Mathf.Min(hotelAI.m_rooms, HotelUnitsUtil.CountHotelUnits(data.m_citizenUnits));
            int suites;
            int comforts;
            if (rooms <= VillaHotelMaxRooms && hotelAI.m_minRoomCost >= VillaHotelMinRoomCost)
            {
                suites = rooms;
                comforts = 0;
            }
            else
            {
                int stars = Mathf.Clamp((int)hotelAI.m_stars, 1, 5) - 1;
                suites = Mathf.RoundToInt(rooms * SuitePercent[stars] / 100f);
                comforts = Mathf.RoundToInt(rooms * ComfortPercent[stars] / 100f);
            }

            int standards = rooms - suites - comforts;
            int room = 0;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < instance.m_units.m_size; unit = instance.m_units.m_buffer[unit].m_nextUnit, num++)
            {
                if ((instance.m_units.m_buffer[unit].m_flags & CitizenUnit.Flags.Hotel) == 0)
                {
                    continue;
                }

                int roomType = room < standards ? Standard
                    : room < standards + comforts ? Comfort
                    : room < rooms ? Suite
                    : None;
                instance.m_units.m_buffer[unit].m_goods = (ushort)roomType;
                room++;
            }
        }

        public static RoomStats GetRoomStats(ref Building data, HotelAI hotelAI)
        {
            var stats = new RoomStats
            {
                Total = new int[4],
                Used = new int[4],
                Open = new int[4],
                Price = new int[4],
            };

            CitizenUnit[] units = Singleton<CitizenManager>.instance.m_units.m_buffer;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < units.Length; unit = units[unit].m_nextUnit, num++)
            {
                int roomType = GetRoomType(ref units[unit]);
                if (roomType != None)
                {
                    stats.Total[roomType]++;
                    if (!units[unit].Empty())
                    {
                        stats.Used[roomType]++;
                    }
                }
            }

            int rooms = stats.AllTotal;
            if (rooms == 0)
            {
                return stats;
            }

            float averageWeight = 0f;
            for (int roomType = Standard; roomType <= Suite; roomType++)
            {
                averageWeight += PriceWeights[roomType] * stats.Total[roomType] / rooms;
            }

            for (int roomType = Standard; roomType <= Suite; roomType++)
            {
                stats.Price[roomType] = Mathf.RoundToInt(data.m_roomCost * PriceWeights[roomType] / averageWeight);
                stats.Open[roomType] = Mathf.RoundToInt(stats.Total[roomType] * GetOpenShare(ref data, hotelAI, roomType));
            }

            return stats;
        }

        /// <summary>
        /// Counts the rooms and the occupied rooms of the hotel, without the prices.
        /// </summary>
        public static void CountRooms(ref Building data, out int used, out int total)
        {
            used = 0;
            total = 0;
            CitizenUnit[] units = Singleton<CitizenManager>.instance.m_units.m_buffer;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < units.Length; unit = units[unit].m_nextUnit, num++)
            {
                if (GetRoomType(ref units[unit]) != None)
                {
                    total++;
                    if (!units[unit].Empty())
                    {
                        used++;
                    }
                }
            }
        }

        /// <summary>
        /// Finds a free room. New tourists book any room on offer. Guests with a known wealth take the best room
        /// they can afford, and a more expensive one only when nothing else is on offer. Returns 0 without a free room.
        /// </summary>
        public static uint FindRoom(ref Building data, HotelAI hotelAI, bool isNewTourist, Citizen.Wealth wealth)
        {
            RoomStats stats = GetRoomStats(ref data, hotelAI);
            int roomType = isNewTourist ? GetRandomFreeType(ref stats) : GetBestFreeType(ref stats, wealth);
            if (roomType == None)
            {
                return 0u;
            }

            CitizenUnit[] units = Singleton<CitizenManager>.instance.m_units.m_buffer;
            int num = 0;
            for (uint unit = data.m_citizenUnits; unit != 0 && num < units.Length; unit = units[unit].m_nextUnit, num++)
            {
                if (GetRoomType(ref units[unit]) == roomType && units[unit].Empty())
                {
                    return unit;
                }
            }

            return 0u;
        }

        /// <summary>
        /// Finds an empty room for somebody who already stays in the hotel, so the rooms on offer do not matter.
        /// Uses the same order as a booking: the best room they can afford, then a more expensive one. Returns 0 when there is none.
        /// </summary>
        public static uint FindEmptyRoom(uint firstUnit, Citizen.Wealth wealth)
        {
            CitizenUnit[] units = Singleton<CitizenManager>.instance.m_units.m_buffer;
            uint[] emptyRooms = new uint[4];
            int num = 0;
            for (uint unit = firstUnit; unit != 0 && num < units.Length; unit = units[unit].m_nextUnit, num++)
            {
                int roomType = GetRoomType(ref units[unit]);
                if (roomType != None && emptyRooms[roomType] == 0 && units[unit].Empty())
                {
                    emptyRooms[roomType] = unit;
                }
            }

            int ownType = GetOwnType(wealth);
            for (int roomType = ownType; roomType >= Standard; roomType--)
            {
                if (emptyRooms[roomType] != 0)
                {
                    return emptyRooms[roomType];
                }
            }

            for (int roomType = ownType + 1; roomType <= Suite; roomType++)
            {
                if (emptyRooms[roomType] != 0)
                {
                    return emptyRooms[roomType];
                }
            }

            return 0u;
        }

        private static int GetOwnType(Citizen.Wealth wealth) => wealth switch
        {
            Citizen.Wealth.Low => Standard,
            Citizen.Wealth.Medium => Comfort,
            _ => Suite,
        };

        private static int GetRandomFreeType(ref RoomStats stats)
        {
            int free = 0;
            for (int roomType = Standard; roomType <= Suite; roomType++)
            {
                free += Mathf.Max(0, stats.Open[roomType] - stats.Used[roomType]);
            }

            if (free == 0)
            {
                return None;
            }

            int room = Singleton<SimulationManager>.instance.m_randomizer.Int32((uint)free);
            for (int roomType = Standard; roomType <= Suite; roomType++)
            {
                room -= Mathf.Max(0, stats.Open[roomType] - stats.Used[roomType]);
                if (room < 0)
                {
                    return roomType;
                }
            }

            return None;
        }

        private static int GetBestFreeType(ref RoomStats stats, Citizen.Wealth wealth)
        {
            int ownType = GetOwnType(wealth);

            for (int roomType = ownType; roomType >= Standard; roomType--)
            {
                if (stats.Used[roomType] < stats.Open[roomType])
                {
                    return roomType;
                }
            }

            for (int roomType = ownType + 1; roomType <= Suite; roomType++)
            {
                if (stats.Used[roomType] < stats.Open[roomType])
                {
                    return roomType;
                }
            }

            return None;
        }

        // The game's own calculation of the rooms on offer, for one room type
        private static float GetOpenShare(ref Building data, HotelAI hotelAI, int roomType)
        {
            float price = hotelAI.m_minRoomCost != hotelAI.m_maxRoomCost
                ? (float)(data.m_roomCost - hotelAI.m_minRoomCost) / (hotelAI.m_maxRoomCost - hotelAI.m_minRoomCost)
                : 0.5f;
            price = Mathf.Clamp01(price * PriceSensitivity[roomType]);

            int popularity = data.m_customBuffer1;
            ImmaterialResourceProperties.RoomPrice[] roomPrices = Singleton<ImmaterialResourceManager>.instance.m_properties.m_hotel.m_roomPrices;
            for (int i = 0; i < roomPrices.Length; i++)
            {
                if (roomPrices[i].m_fromPopularity <= popularity && popularity <= roomPrices[i].m_toPopularity)
                {
                    float share = roomPrices[i].m_price.Evaluate(price);
                    if (data.m_eventIndex != 0 && (Singleton<EventManager>.instance.m_events.m_buffer[data.m_eventIndex].m_flags & EventData.Flags.Active) != 0)
                    {
                        share = Mathf.Max(share * 2f, 0.5f);
                    }

                    return Mathf.Clamp01(share);
                }
            }

            return 1f;
        }
    }
}
