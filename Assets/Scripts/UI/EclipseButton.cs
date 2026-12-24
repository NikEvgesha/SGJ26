using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LittlePlanet.UI
{
    internal sealed class EclipseButton : Button
    {
        public Action<bool> Hover;
        public override void OnPointerEnter(PointerEventData e)
        {
            base.OnPointerEnter(e);
            Hover?.Invoke(true);
        }

        public override void OnPointerExit(PointerEventData e)
        {
            base.OnPointerExit(e);
            Hover?.Invoke(false);
        }

        protected override void OnDisable()
        {
            Hover?.Invoke(false);
            base.OnDisable();
        }
    }
}
