using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // A button pressed for an older offer cannot release into its replacement.
    public sealed class MarketChoice : MonoBehaviour, IPointerDownHandler, IPointerClickHandler,
        IPointerEnterHandler, IPointerExitHandler, IPointerUpHandler
    {
        Action activate, pressed;
        public bool Hovered { get; private set; }
        public bool Held { get; private set; }
        Image plate;
        Color mainColor, hoverColor;
        public void Highlight(Color active)
        {
            plate = GetComponent<Image>();
            mainColor = plate.color;
            hoverColor = active;
        }
        public void Bind(Action action) { activate=action; pressed=null; Held=false; }
        public void OnPointerEnter(PointerEventData data) { Hovered = true; Refresh(); }
        public void OnPointerExit(PointerEventData data) { Hovered = false; Refresh(); }
        public void OnPointerUp(PointerEventData data) { Held = false; Refresh(); }
        void Refresh()
        {
            if (plate) plate.color = Hovered ? (Held ? Color.Lerp(mainColor, hoverColor, .42f) : hoverColor) : mainColor;
        }
        public void OnPointerDown(PointerEventData data)
        {
            if(data.button!=PointerEventData.InputButton.Left) return;
            pressed=activate;
            Held=true;
            Refresh();
        }
        public void OnPointerClick(PointerEventData data)
        {
            var action=pressed; pressed=null;
            if(data.button==PointerEventData.InputButton.Left && action==activate) action?.Invoke();
        }
        void OnDisable() { pressed=null; Hovered=Held=false; Refresh(); }
    }
}
