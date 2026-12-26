using ColossalFramework;
using ColossalFramework.UI;
using CombinedAIS.Utils;
using UnityEngine;

namespace CombinedAIS.UI
{
    /// <summary>
    /// A second bar below the guests and the price slider of the hotel info panel, with the used rooms and the price of every room type.
    /// The bar and its boxes look like the ones of the game.
    /// </summary>
    public static class HotelRoomTypesPanel
    {
        private const float DistanceToPriceBar = 8f;
        private const float SideMargin = 8f;
        private const float TypeDistance = 12f;
        private const float RoomsWidth = 86f;
        private const float PriceDistance = 4f;
        private const float PriceWidth = 46f;
        private const float NoRoomsOpacity = 0.4f;

        private static readonly string[] TypeNames = [string.Empty, "Standard", "Comfort", "Suite"];

        private static UIPanel s_panel;
        private static UILabel s_roomsLabel;
        private static UILabel s_roomCountLabel;
        private static UIPanel[] s_typePanels;
        private static UILabel[] s_roomLabels;
        private static UILabel[] s_priceLabels;

        public static void Refresh(UIComponent hotelPanel, ushort buildingID, ref float baseHeight)
        {
            if (!HotelUnitsUtil.IsHotel(buildingID))
            {
                return;
            }

            // The hotel panel is a new one in every loaded city
            if (s_panel == null)
            {
                Create(hotelPanel, ref baseHeight);
            }

            ref Building data = ref Singleton<BuildingManager>.instance.m_buildings.m_buffer[buildingID];
            HotelRoomTypes.RoomStats stats = HotelRoomTypes.GetRoomStats(ref data, (HotelAI)data.Info.m_buildingAI);
            int usedRooms = 0;
            for (int roomType = HotelRoomTypes.Standard; roomType <= HotelRoomTypes.Suite; roomType++)
            {
                usedRooms += stats.Used[roomType];
                bool hasRooms = stats.Total[roomType] > 0;
                s_roomLabels[roomType].text = hasRooms ? stats.Used[roomType] + "/" + stats.Total[roomType] : "-";
                s_priceLabels[roomType].text = hasRooms ? stats.Price[roomType] + "₡" : "-";
                s_typePanels[roomType].opacity = hasRooms ? 1f : NoRoomsOpacity;
                s_typePanels[roomType].tooltip = hasRooms ? "Rooms on offer at this price and popularity: " + stats.Open[roomType] : string.Empty;
            }

            // The game shows the guests here, but the price is for a room
            s_roomsLabel.text = "Rooms";
            s_roomCountLabel.text = usedRooms + "/" + stats.AllTotal;
        }

        private static void Create(UIComponent hotelPanel, ref float baseHeight)
        {
            UIPanel priceSection = hotelPanel.Find<UIPanel>("PriceSection");
            UIPanel priceBar = priceSection.Find<UIPanel>("Background");
            UIPanel guestsBox = priceBar.Find<UIPanel>("GuestsSection");
            UILabel guestsLabel = guestsBox.Find<UILabel>("LabelGuests");
            UILabel guestCountLabel = guestsBox.Find<UILabel>("LabelGuestCount");
            UILabel priceLabel = priceBar.Find<UILabel>("LabelTicketPrice");

            s_roomsLabel = guestsLabel;
            s_roomCountLabel = guestCountLabel;

            MakeSpace(hotelPanel, priceBar.height + DistanceToPriceBar, ref baseHeight);

            s_panel = AddBox(hotelPanel, priceBar, priceBar.width);
            s_panel.name = "CombinedAISHotelRoomTypes";
            s_panel.relativePosition = priceSection.relativePosition + priceBar.relativePosition + new Vector3(0f, priceBar.height + DistanceToPriceBar);

            s_typePanels = new UIPanel[TypeNames.Length];
            s_roomLabels = new UILabel[TypeNames.Length];
            s_priceLabels = new UILabel[TypeNames.Length];
            float typeWidth = RoomsWidth + PriceDistance + PriceWidth;
            for (int roomType = HotelRoomTypes.Standard; roomType <= HotelRoomTypes.Suite; roomType++)
            {
                UIPanel typePanel = s_panel.AddUIComponent<UIPanel>();
                typePanel.size = new Vector2(typeWidth, guestsBox.height);
                typePanel.relativePosition = new Vector3(SideMargin + ((roomType - 1) * (typeWidth + TypeDistance)), guestsBox.relativePosition.y);
                s_typePanels[roomType] = typePanel;

                UIPanel roomsBox = AddBox(typePanel, guestsBox, RoomsWidth);
                roomsBox.relativePosition = Vector3.zero;
                roomsBox.isInteractive = false;

                UILabel nameLabel = AddLabel(roomsBox, guestsLabel, RoomsWidth);
                nameLabel.relativePosition = new Vector3(0f, guestsLabel.relativePosition.y);
                nameLabel.text = TypeNames[roomType] + ":";

                s_roomLabels[roomType] = AddLabel(roomsBox, guestCountLabel, RoomsWidth);
                s_roomLabels[roomType].relativePosition = new Vector3(0f, guestCountLabel.relativePosition.y);

                s_priceLabels[roomType] = AddLabel(typePanel, priceLabel, PriceWidth);
                s_priceLabels[roomType].relativePosition = new Vector3(RoomsWidth + PriceDistance, Mathf.Round((typePanel.height - priceLabel.height) / 2f));
            }
        }

        // The game sets the height from the base height for every hotel. The buttons and the hotel chain are anchored to the bottom and move with it
        private static void MakeSpace(UIComponent hotelPanel, float space, ref float baseHeight)
        {
            baseHeight += space;
            hotelPanel.height += space;
            hotelPanel.Find<UIPanel>("FinanceSection").relativePosition += new Vector3(0f, space);
            hotelPanel.Find<UIPanel>("EventSection").relativePosition += new Vector3(0f, space);
        }

        private static UIPanel AddBox(UIComponent parent, UIPanel source, float width)
        {
            UIPanel box = parent.AddUIComponent<UIPanel>();
            box.atlas = source.atlas;
            box.backgroundSprite = source.backgroundSprite;
            box.color = source.color;
            box.size = new Vector2(width, source.height);
            return box;
        }

        private static UILabel AddLabel(UIComponent parent, UILabel source, float width)
        {
            UILabel label = parent.AddUIComponent<UILabel>();
            label.autoSize = false;
            label.atlas = source.atlas;
            label.backgroundSprite = source.backgroundSprite;
            label.color = source.color;
            label.font = source.font;
            label.textColor = source.textColor;
            label.textScale = source.textScale;
            label.textAlignment = UIHorizontalAlignment.Center;
            label.verticalAlignment = source.verticalAlignment;
            label.padding = source.padding;
            label.size = new Vector2(width, source.height);

            // The tooltip belongs to the whole room type
            label.isInteractive = false;
            return label;
        }
    }
}
