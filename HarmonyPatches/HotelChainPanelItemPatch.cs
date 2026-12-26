using ColossalFramework;
using ColossalFramework.UI;
using CombinedAIS.Utils;
using HarmonyLib;

namespace CombinedAIS.HarmonyPatches
{
    /// <summary>
    /// Shows the real rooms of every hotel in the hotel chain list. The game shows the rooms of the AI, which all the hotels of the same kind share.
    /// The total of the list needs no patch: the game asks for the profit of a hotel before it adds the rooms, and that sets the rooms of its variation.
    /// </summary>
    [HarmonyPatch(typeof(HotelChainPanelItem), "Refresh")]
    public static class HotelChainPanelItemPatch
    {
        // The list is not worth stopping the whole mod when the game does not have the method
        [HarmonyPrepare]
        public static bool Prepare() => AccessTools.DeclaredMethod(typeof(HotelChainPanelItem), "Refresh") != null;

        [HarmonyPostfix]
        public static void Refresh(ushort ___m_building, UILabel ___m_labelGuests)
        {
            if (HotelUnitsUtil.IsHotel(___m_building))
            {
                HotelRoomTypes.CountRooms(ref Singleton<BuildingManager>.instance.m_buildings.m_buffer[___m_building], out int used, out int total);
                ___m_labelGuests.text = used + "/" + total;
            }
        }
    }
}
