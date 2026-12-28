using System.Collections.Generic;
using LittlePlanet.PlanetSystem;
using TMPro;
using UnityEngine;

namespace LittlePlanet.UI
{
    // One small pool per HUD. Only remote, unboarded suits enter the draw list.
    internal sealed class CrewMarkers
    {
        private sealed class Tag
        {
            internal TMP_Text label;
            internal ulong peer;
            internal float retry;
            internal float halfWidth;
        }

        private readonly RectTransform canvas;
        private readonly TMP_FontAsset font;
        private readonly PlanetSteamSession steam;
        private readonly List<Tag> tags=new();

        internal CrewMarkers(RectTransform canvas,TMP_FontAsset font,PlanetSteamSession steam)
        {
            this.canvas=canvas;
            this.font=font;
            this.steam=steam;
        }

        private Tag Create()
        {
            var obj=new GameObject("Crew name",typeof(RectTransform)) {layer=5};
            obj.transform.SetParent(canvas,false);
            var label=obj.AddComponent<TextMeshProUGUI>();
            label.rectTransform.sizeDelta=new Vector2(220,32);
            label.font=font;
            label.fontSize=19;
            label.alignment=TextAlignmentOptions.Center;
            label.color=new Color(.83f,.96f,1);
            label.outlineColor=new Color32(4,17,32,255);
            label.outlineWidth=.24f;
            label.raycastTarget=false;
            label.richText=false;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.overflowMode=TextOverflowModes.Ellipsis;
            var tag=new Tag {label=label};
            tags.Add(tag);
            return tag;
        }

        // Stack only names that actually intersect, starting just above the helmet.
        private Vector2 Place(int index,Vector2 pos,float top)
        {
            float step=pos.y>top-62*index ? -32 : 32;
            for (int j=0;j<index;j++)
            {
                var previous=tags[j];
                if (!previous.label.enabled) continue;
                var other=previous.label.rectTransform.anchoredPosition;
                if (Mathf.Abs(other.x-pos.x)>previous.halfWidth+tags[index].halfWidth+8 ||
                    Mathf.Abs(other.y-pos.y)>=31) continue;
                pos.y=other.y+step;
                j=-1;
            }
            return pos;
        }

        internal void Hide()
        {
            foreach (var tag in tags) tag.label.enabled=false;
        }

        internal void Draw(Camera camera,Dictionary<ulong,SurfaceGear> suits)
        {
            int used=0;
            var size=canvas.rect.size;
            foreach (var pair in suits)
            {
                var tag=used<tags.Count ? tags[used] : Create();
                used++;
                var text=tag.label;
                var point=camera.WorldToViewportPoint(pair.Value.MarkerPosition);
                bool visible=point.z>camera.nearClipPlane && point.x>0 && point.x<1 && point.y>0 && point.y<1;
                text.enabled=visible;
                if (!visible) continue;
                if (tag.peer!=pair.Key || Time.unscaledTime>=tag.retry)
                {
                    tag.peer=pair.Key;
                    var name=steam.GetPersonaName(pair.Key);
                    tag.retry=name==null ? Time.unscaledTime+2 : float.PositiveInfinity;
                    text.text=name?.Replace('\n',' ').Replace('\r',' ') ?? $"Игрок {used}";
                    tag.halfWidth=Mathf.Min(text.preferredWidth,220)*.5f;
                }
                var pos=new Vector2((point.x-.5f)*size.x,(point.y-.5f)*size.y+19);
                float edge=Mathf.Max(0,size.x*.5f-tag.halfWidth-4);
                pos.x=Mathf.Clamp(pos.x,-edge,edge);
                float top=size.y*.5f-28;
                pos.y=Mathf.Min(pos.y,top);
                text.rectTransform.anchoredPosition=Place(used-1,pos,top);
            }
            for (int i=used;i<tags.Count;i++) tags[i].label.enabled=false;
        }
    }
}
